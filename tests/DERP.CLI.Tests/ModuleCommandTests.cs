using System.Text.Json;

namespace DERP.CLI.Tests;

public sealed class ModuleCommandTests
{
    [Test]
    public async Task List_and_show_are_database_free_structured_discovery()
    {
        var output = new StringWriter(); var error = new StringWriter();
        var app = new CliApp(new StringReader(""), output, error);
        Assert.That(await app.RunAsync(["modules", "list", "--subsystem", "wms", "--json"]), Is.Zero);
        using (var document = JsonDocument.Parse(output.ToString()))
        {
            Assert.That(document.RootElement.GetProperty("total").GetInt32(), Is.EqualTo(3));
            Assert.That(document.RootElement.GetProperty("modules").GetArrayLength(), Is.EqualTo(3));
        }
        output.GetStringBuilder().Clear();
        Assert.That(await app.RunAsync(["modules", "show", "wms.stock", "--json"]), Is.Zero);
        using var detail = JsonDocument.Parse(output.ToString());
        Assert.That(detail.RootElement.GetProperty("module").GetProperty("qualifiedKey").GetString(), Is.EqualTo("wms.stock"));
        Assert.That(detail.RootElement.GetProperty("module").GetProperty("resources")[0].GetProperty("id").GetString(), Is.EqualTo("stock.movements"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public async Task Module_surface_reports_actual_registered_CLI_commands_and_argument_contracts_without_reading_defaults()
    {
        var output = new StringWriter(); var error = new StringWriter();
        Assert.That(await new CliApp(new StringReader(""), output, error).RunAsync(["modules", "show", "ims.inventory", "--json"]), Is.Zero);
        using var document = JsonDocument.Parse(output.ToString());
        var surfaces = document.RootElement.GetProperty("surfaces").EnumerateArray().ToArray();
        var update = surfaces.Single(s => s.GetProperty("invocation").GetString() == "item measurements update");
        Assert.That(update.GetProperty("origin").GetString(), Is.EqualTo("transport"));
        Assert.That(update.GetProperty("effect").GetString(), Is.EqualTo("write"));
        Assert.That(update.GetProperty("requestContracts").TryGetProperty("option:--version", out _), Is.True);
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public async Task Schemas_export_registered_contracts_without_database_or_arbitrary_type_loading()
    {
        var output = new StringWriter(); var error = new StringWriter();
        var app = new CliApp(new StringReader(""), output, error);
        Assert.That(await app.RunAsync(["modules", "schemas", "module-management", "modules.list", "--json"]), Is.Zero);
        using var document = JsonDocument.Parse(output.ToString());
        Assert.That(document.RootElement.GetProperty("request").GetProperty("properties").TryGetProperty("limit", out _), Is.True);
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase(new[] { "modules", "show", "unknown", "--json" }, 3)]
    [TestCase(new[] { "modules", "list", "--limit", "101", "--json" }, 2)]
    public async Task Discovery_has_existing_machine_readable_error_conventions(string[] args, int expected)
    {
        var output = new StringWriter(); var error = new StringWriter();
        Assert.That(await new CliApp(new StringReader(""), output, error).RunAsync(args), Is.EqualTo(expected));
        using var document = JsonDocument.Parse(error.ToString());
        Assert.That(document.RootElement.GetProperty("code").GetInt32(), Is.EqualTo(expected));
    }
}
