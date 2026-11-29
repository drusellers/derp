namespace DERP.CLI.Tests;

public sealed class InventoryPlanningDiscoveryTests
{
    [TestCase(new[] { "planning", "inventory", "--help" }, "--warehouse")]
    [TestCase(new[] { "planning", "proposals", "refresh-bulk", "--help" }, "--file")]
    [TestCase(new[] { "planning", "proposals", "preview-refresh-bulk", "--help" }, "--file")]
    public async Task Inventory_and_bulk_help_are_offline(string[] args, string expected)
    {
        var output = new StringWriter(); var error = new StringWriter();
        var app = new CliApp(new StringReader(""),output,error);
        Assert.That(await app.RunAsync(args),Is.Zero);
        Assert.That(output.ToString(),Does.Contain(expected));
    }
}
