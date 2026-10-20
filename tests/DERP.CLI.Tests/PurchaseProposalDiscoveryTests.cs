using System.Text.Json;
using DERP.Planning;

namespace DERP.CLI.Tests;

public sealed class PurchaseProposalDiscoveryTests
{
    [TestCase("RefreshPurchaseProposals")]
    [TestCase("ConvertPurchaseProposals")]
    public async Task Proposal_graphs_and_discovery_are_offline_and_use_executable_definitions(string verb)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var app = new CliApp(new StringReader(""), output, error);
        Assert.That(await app.RunAsync(["--connection", "", "--actor", "", "planning", "proposals", "graph", verb]), Is.Zero);
        Assert.That(output.ToString().TrimEnd(), Is.EqualTo(PurchaseProposalOperations.Graph(verb).ToMermaid()));
        output.GetStringBuilder().Clear();
        Assert.That(await app.RunAsync(["--connection", "", "--actor", "", "planning", "proposals", "operations", "--json"]), Is.Zero);
        Assert.That(JsonDocument.Parse(output.ToString()).RootElement.GetArrayLength(), Is.EqualTo(2));
        output.GetStringBuilder().Clear();
        Assert.That(await app.RunAsync(["--connection", "", "--actor", "", "planning", "proposals", "graph", verb, "--version", "99"]), Is.EqualTo(2));
    }
}
