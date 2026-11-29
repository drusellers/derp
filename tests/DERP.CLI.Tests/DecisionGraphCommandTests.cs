using System.Text.Json;
using DERP.Abstractions;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using DERP.Stock;

namespace DERP.CLI.Tests;

public sealed class DecisionGraphCommandTests
{
    [TestCase("sales")]
    [TestCase("purchasing")]
    [TestCase("stock")]
    public async Task Discovery_is_offline_and_reports_current_executable_definitions(string group)
    {
        var result = await Run(group, "operations", "--json");
        Assert.That(result.Code, Is.Zero, result.Error);
        var rows = JsonDocument.Parse(result.Output).RootElement;
        Assert.That(rows.GetArrayLength(), Is.GreaterThan(0));
        var expected = group switch
        {
            "sales" => SalesAccounting.Operations,
            "purchasing" => PurchasingAccounting.Operations,
            _ => new[] { new ProcessOperation("Receipt", "", "", "", StockOperations.PostingGraph),
                new ProcessOperation("Issue", "", "", "", StockOperations.PostingGraph),
                new ProcessOperation("Adjustment", "", "", "", StockOperations.PostingGraph),
                new ProcessOperation("Transfer", "", "", "", StockOperations.PostingGraph) }
        };
        Assert.That(rows.GetArrayLength(), Is.EqualTo(expected.Count));
        foreach (var row in rows.EnumerateArray())
        {
            var operation = expected.Single(o => o.Verb == row.GetProperty("verb").GetString());
            Assert.That(row.GetProperty("graphId").GetString(), Is.EqualTo(operation.Graph!.Id));
            Assert.That(row.GetProperty("version").GetInt32(), Is.EqualTo(operation.Graph.Version));
        }
        var human = await Run(group, "operations");
        Assert.That(human.Code, Is.Zero, human.Error);
        Assert.That(human.Output, Does.Contain(expected[0].Verb));
    }

    [TestCase("sales", "CloseOrder", 1)]
    [TestCase("sales", "CloseOrder", 2)]
    [TestCase("sales", "CancelOrder", 1)]
    [TestCase("sales", "ShipOrder", 1)]
    [TestCase("purchasing", "ReceivePurchaseOrder", 1)]
    [TestCase("purchasing", "ReceivePurchaseOrder", 2)]
    [TestCase("purchasing", "PrepareVendorInvoice", 2)]
    [TestCase("purchasing", "SchedulePurchaseOrderLine", 1)]
    [TestCase("stock", "StockPosting", 1)]
    [TestCase("stock", "Transfer", 1)]
    public async Task Mermaid_and_json_are_exported_from_the_exact_selected_definition(string group, string operation, int version)
    {
        var expected = group switch
        {
            "sales" => SalesAccounting.OperationGraph(operation, version),
            "purchasing" => PurchasingAccounting.OperationGraph(operation, version),
            _ => StockOperations.Graph(version)
        };
        var result = await Run(group, "graph", operation, "--version", version.ToString());
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(result.Output.TrimEnd(), Is.EqualTo(expected.ToMermaid()));
        Assert.That(result.Output, Does.StartWith("flowchart TD"));
        var json = await Run(group, "graph", operation, "--version", version.ToString(), "--json");
        Assert.That(json.Code, Is.Zero, json.Error);
        var definition = JsonDocument.Parse(json.Output).RootElement;
        Assert.That(definition.GetProperty("id").GetString(), Is.EqualTo(expected.Id));
        Assert.That(definition.GetProperty("version").GetInt32(), Is.EqualTo(expected.Version));
        Assert.That(definition.GetProperty("nodes").GetArrayLength(), Is.EqualTo(expected.Nodes.Count));
    }

    [TestCase("sales", "CloseOrder")]
    [TestCase("purchasing", "PrepareVendorInvoice")]
    [TestCase("stock", "StockPosting")]
    public async Task Omitted_version_means_current(string group, string operation)
    {
        var expected = group switch
        {
            "sales" => SalesAccounting.OperationGraph(operation),
            "purchasing" => PurchasingAccounting.OperationGraph(operation),
            _ => StockOperations.PostingGraph
        };
        var result = await Run(group, "graph", operation, "--json");
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(JsonDocument.Parse(result.Output).RootElement.GetProperty("version").GetInt32(), Is.EqualTo(expected.Version));
    }

    [TestCase("sales", "graph", "unknown")]
    [TestCase("sales", "graph", "CloseOrder", "--version", "99")]
    [TestCase("purchasing", "graph", "PrepareVendorInvoice", "--version", "0")]
    [TestCase("purchasing", "graph", "SchedulePurchaseOrderLine", "--version", "2")]
    [TestCase("stock", "graph", "StockPosting", "--version", "99")]
    [TestCase("stock", "graph", "unknown")]
    public async Task Unknown_definitions_and_versions_fail_without_falling_back(params string[] args)
    {
        var result = await Run(args.Concat(new[] { "--json" }).ToArray());
        Assert.That(result.Code, Is.EqualTo(2));
        Assert.That(result.Output, Is.Empty);
        Assert.That(JsonDocument.Parse(result.Error).RootElement.GetProperty("code").GetInt32(), Is.EqualTo(2));
    }

    private static async Task<(int Code, string Output, string Error)> Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        // Explicit empty connection/actor prove static discovery never enters database binding.
        var code = await new CliApp(new StringReader(""), output, error)
            .RunAsync(new[] { "--connection", "", "--actor", "" }.Concat(args).ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
