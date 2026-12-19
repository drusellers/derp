using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;

namespace DERP.Web.Tests;

public sealed class McpReferenceTests
{
    [Test]
    public async Task Documentation_lists_the_same_tools_as_mcp_and_shows_their_contracts()
    {
        await using var factory = Factory("ui,api");
        using var client = factory.CreateClient();
        var hub = await client.GetStringAsync("/documentation");
        Assert.That(hub, Does.Contain("href=\"/documentation/mcp\">MCP reference"));
        var html = await client.GetStringAsync("/documentation/mcp");
        Assert.That(html, Does.Contain("<h1>MCP reference</h1>").And.Contain("id=\"mcp-section-fms\"")
            .And.Contain("<h3>DERP.Payables</h3>").And.Contain("id=\"mcp-section-platform\"").And.Contain("<h3>DERP.EventManagement</h3>"));
        Assert.That(html.IndexOf("id=\"mcp-section-fms\"", StringComparison.Ordinal),
            Is.LessThan(html.IndexOf("id=\"mcp-section-platform\"", StringComparison.Ordinal)));

        await using var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(client.BaseAddress!, "/mcp"), EnableStandaloneGetStream = false
        }, client);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tools = await mcp.ListToolsAsync();
        var documented = Regex.Matches(html, "<summary><code>([^<]+)</code>").Select(match => match.Groups[1].Value);
        Assert.That(tools.Select(tool => tool.Name), Does.Contain("resolve_ui_address").And.Contain("post_vendor_invoice"));
        Assert.That(documented, Is.EquivalentTo(tools.Select(tool => tool.Name)));
        using var surface = JsonDocument.Parse(await client.GetStringAsync("/api/modules/module-management/surface"));
        var mcpBindings = surface.RootElement.GetProperty("data").GetProperty("surfaces").EnumerateArray()
            .Where(row => row.GetProperty("channel").GetString() == "mcp").ToArray();
        Assert.That(mcpBindings, Has.Length.EqualTo(4));
        foreach (var binding in mcpBindings)
            Assert.That(tools.Select(tool => tool.Name), Does.Contain(binding.GetProperty("invocation").GetString()));

        var filtered = await client.GetStringAsync("/documentation/mcp?q=RESOLVE_UI_ADDRESS");
        Assert.That(filtered, Does.Contain("<summary><code>resolve_ui_address</code> · Read only")
            .And.Contain("Input schema").And.Contain("Output schema").And.Contain("&quot;address&quot;")
            .And.Not.Contain("<summary><code>post_vendor_invoice</code>"));
        var write = await client.GetStringAsync("/documentation/mcp?q=DERP.Payables");
        Assert.That(write, Does.Contain("<summary><code>post_vendor_invoice</code> · Writes state")
            .And.Contain("May make destructive changes.").And.Not.Contain("id=\"mcp-section-platform\""));
    }

    [Test]
    public async Task Reference_does_not_enable_mcp_in_production_or_on_a_ui_only_host()
    {
        await using var full = Factory("ui,api");
        await using var production = full.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = production.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var html = await client.GetStringAsync("/documentation/mcp");
        Assert.That(html, Does.Contain("resolve_ui_address").And.Contain("The MCP endpoint is not enabled in this environment."));
        using var unavailable = await client.GetAsync("/mcp");
        Assert.That(unavailable.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        await using var ui = Factory("ui");
        using var uiClient = ui.CreateClient();
        var uiHtml = await uiClient.GetStringAsync("/documentation/mcp");
        Assert.That(uiHtml, Does.Contain("No MCP tools are registered on this host.").And.Not.Contain("resolve_ui_address"));
    }

    private static DerpWebApiTests.DerpWebApplicationFactory Factory(string roles) => new(
        new Dictionary<string, string?> { ["Runtime:Roles"] = roles });
}
