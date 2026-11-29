using System.Text.Json;
using DERP.Abstractions;
using DERP.FunctionalDesign;
using DERP.OrderToCash;
using DERP.Planning;
using DERP.ProcureToPay;
using DERP.Stock;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class DecisionGraphsModel : PageModel
{
    public sealed record GraphEntry(string Process, string ProcessLabel, DecisionGraph Graph);
    public static IReadOnlyList<GraphEntry> Catalog { get; } = SalesAccounting.Operations
        .Select(o => new GraphEntry("sales", "Order to cash", o.Graph!))
        .Concat(PurchasingAccounting.Operations.Select(o => new GraphEntry("purchasing", "Procure to pay", o.Graph!)))
        .Concat(new[] { "RefreshPurchaseProposals", "ConvertPurchaseProposals" }
            .Select(verb => new GraphEntry("planning", "Purchase proposals", PurchaseProposalOperations.Graph(verb))))
        .Concat(new[] { "CreateDesign", "SaveDesignAnswers", "ApplyDesign" }
            .Select(verb => new GraphEntry("setup", "Functional design", DesignGraphs.Get(verb))))
        .Append(new("stock", "Stock", StockOperations.PostingGraph)).ToArray();

    public GraphEntry Selected { get; private set; } = null!;
    public DecisionGraph Graph { get; private set; } = null!;
    // Orientation only, independent of authorization and historical graph semantics.
    public ErpRole ResponsibleRole => ErpRoles.Get((Selected.Process, Graph.Id) switch
    {
        ("sales", "ShipOrder" or "AllocateStock" or "ReleaseAllocation" or "AllocateAndShip") or ("purchasing", "ReceivePurchaseOrder") or ("stock", _) => "warehouse",
        ("sales", "ScheduleOrderLine") or ("purchasing", "SchedulePurchaseOrderLine") or ("planning", _) => "planning",
        ("sales", "PrepareInvoice" or "CancelDraftInvoice" or "PostInvoice" or "RecordReceipt" or "PostReceipt" or "ApplyReceipt" or "AssignOrderPayment") => "receivables",
        ("purchasing", "PrepareVendorInvoice" or "CancelDraftVendorInvoice" or "PostVendorInvoice" or "RecordVendorPayment" or "PostVendorPayment" or "ApplyVendorPayment" or "AssignOrderPayment") => "payables",
        ("sales", _) => "sales",
        ("purchasing", _) => "purchasing",
        _ => "setup"
    });
    // Default JSON encoding escapes HTML-sensitive characters before embedding in a script data block.
    public string GraphJson => JsonSerializer.Serialize(Graph, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public IActionResult OnGet(string process = "sales", string operation = "SubmitOrder", int? version = null)
    {
        if (!ModelState.IsValid) return BadRequest();
        Selected = Catalog.SingleOrDefault(e => e.Process == process && e.Graph.Id == operation)!;
        if (Selected is null) return NotFound();
        try
        {
            Graph = process switch
            {
                "sales" => SalesAccounting.OperationGraph(operation, version),
                "purchasing" => PurchasingAccounting.OperationGraph(operation, version),
                "planning" => PurchaseProposalOperations.Graph(operation, version ?? 1),
                "setup" => DesignGraphs.Get(operation, version ?? 1),
                "stock" => StockOperations.Graph(version ?? StockOperations.PostingGraph.Version),
                _ => throw new ArgumentException("Unknown graph version.")
            };
            Graph.ToMermaid(); // Validate the same definition used for execution and export.
        }
        catch (ArgumentException) { return NotFound(); }
        return Page();
    }

}
