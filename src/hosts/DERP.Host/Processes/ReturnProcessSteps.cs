using DERP.Processes;

namespace DERP.Web.Processes;

public static class ReturnProcessSteps
{
    public static IReadOnlyList<ProcessStep> Define() =>
    [
        Lesson("request", "Capture the return request", "request", "Identify the original customer, order, shipment lines and invoice lines. A request records intent; it neither receives stock nor promises credit.", "Customer return requests and their retained source-line references do not exist yet."),
        Lesson("authorize", "Authorize the merchandise return (RMA)", "authorize", "Return merchandise authorization agrees which shipped quantities may come back. Cumulative quantities and duplicate command protection belong in business operations, not this guide. ReturnOrder approval correction is a different concept.", "OMS merchandise return authorization and over-return protections are not implemented."),
        Lesson("receive", "Receive returned merchandise", "receive", "Record actual quantities received against the authorized shipment lines. Authorization, physical receipt and financial credit are separate. Partial returns must preserve lineage.", "WMS return receiving is not implemented."),
        Lesson("inspect", "Inspect returned goods", "inspect", "Inspect condition before deciding whether stock is usable. Inspection is not automatic permission to restock or issue a credit.", "Return inspection records and decisions are not implemented."),
        Lesson("disposition", "Choose restock, quarantine or scrap", "disposition", "Disposition determines what happens to the physical goods. Restock, quarantine and scrap require explicit inventory capabilities; none can be simulated by changing a process status.", "Return disposition operations are not implemented. Inventory valuation/COGS reversal must be designed before return accounting is introduced."),
        Lesson("credit", "Issue the customer credit", "credit", "A credit memo adjusts the customer obligation and must retain original invoice-line references and prevent over-crediting. Credit without physical return is an alternative path, not a false goods receipt.", "Receivables credit memos and over-credit protections are not implemented."),
        Lesson("settle", "Apply credit or refund cash", "settle", "Apply credit to an outstanding invoice or separately refund previously received cash. Replacement merchandise is another commercial path; it must not be mislabeled as a refund.", "Credit applications, customer refunds and replacement-return operations are not implemented.")
    ];

    private static ProcessStep Lesson(string key, string title, string stage, string lesson, string unavailable) =>
        new(key, title, stage, lesson, null, Repeatable: true, ExpectedEffect: "Conceptual only. No business operation is available and no document is created.", UnavailableReason: unavailable);
}
