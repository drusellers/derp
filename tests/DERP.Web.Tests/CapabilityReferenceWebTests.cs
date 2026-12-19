using System.Net;
using System.Text.Json;
using DERP.CLI;
using ModelContextProtocol.Client;

namespace DERP.Web.Tests;

public sealed class CapabilityReferenceWebTests
{
    [Test]
    public async Task Api_cli_and_mcp_export_the_same_reference_without_business_storage()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        const string module = "fms.general-ledger";
        using var api = JsonDocument.Parse(await client.GetStringAsync("/api/modules/capabilities?module=" + module));
        var reference = api.RootElement.GetProperty("data");

        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.That(await new CliApp(TextReader.Null, output, error).RunAsync([
            "modules", "capabilities", "--module", module, "--connection", "", "--json"
        ]), Is.Zero, error.ToString());
        using var cli = JsonDocument.Parse(output.ToString());
        Assert.That(JsonElement.DeepEquals(reference, cli.RootElement), Is.True, cli.RootElement.ToString());

        await using var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(client.BaseAddress!, "/mcp"), EnableStandaloneGetStream = false
        }, client);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tool = await mcp.CallToolAsync("list_business_capabilities", new Dictionary<string, object?> { ["module"] = module });
        Assert.That(tool.IsError, Is.Not.True);
        Assert.That(JsonElement.DeepEquals(reference, tool.StructuredContent!.Value), Is.True, tool.StructuredContent.Value.ToString());

        using var missing = await client.GetAsync("/api/modules/capabilities?module=unknown");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(missing.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Human_reference_links_to_real_module_operations_and_explicit_relationships()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var glossary = await client.GetStringAsync("/learn/glossary");
        Assert.That(glossary, Does.Contain("href=\"/documentation/capabilities\">Business capability reference"));
        var inventory = await client.GetStringAsync("/documentation/capabilities");
        const string warehouse = "/documentation/modules/warehouse-execution/capabilities";
        const string confirm = "wms.warehouse-execution.confirm-pick";
        Assert.That(inventory, Does.Contain($"href=\"{warehouse}#{confirm}\"")
            .And.Contain("href=\"/api/modules/capabilities\">JSON reference"));
        var subsystem = await client.GetStringAsync("/documentation/subsystems/wms");
        Assert.That(subsystem, Does.Contain($"href=\"{warehouse}\""));
        var detail = await client.GetStringAsync(warehouse);
        Assert.That(detail, Does.Contain($"id=\"{confirm}\"")
            .And.Contain("/warehouse-execution/permissions#permission-wms.warehouse-execution.permissions.confirm-pick-warehouse-work")
            .And.Contain("POST /warehouse/outbound/{id:guid} (Input.Action=Confirm)")
            .And.Contain("/Warehouse/Outbound/Details")
            .And.Contain("/warehouse-execution/operations#operation-wms.warehouse-execution.warehouse-execution-operations.confirm-pick")
            .And.Contain("No explicit event links."));
        var gl = await client.GetStringAsync("/documentation/modules/general-ledger/capabilities");
        Assert.That(gl, Does.Contain("/general-ledger/events#event-derp.fms.gl.journal-posted.v1")
            .And.Contain("No explicit bindings in this host."));
        var events = await client.GetStringAsync("/documentation/modules/general-ledger/events");
        Assert.That(events, Does.Contain("id=\"event-derp.fms.gl.journal-posted.v1\""));
        var empty = await client.GetStringAsync("/documentation/modules/data/capabilities");
        Assert.That(empty, Does.Contain("No business capabilities declared for this module."));
    }

    private static DerpWebApiTests.DerpWebApplicationFactory Factory() => new(new Dictionary<string, string?>
    {
        ["Runtime:Roles"] = "ui,api",
        ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1"
    });
}
