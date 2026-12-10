using DERP.Processes;

namespace DERP.Web.Pages.Processes;

// Host-owned links to existing forms and workspaces, not new commands or process execution handlers.
public sealed record ProcessLearningEntry(ProcessDefinition Definition, string? StartPage = null, string? ContinuePage = null,
    string? StartLabel = null, string? ContinueLabel = null)
{
    public bool HasWalkthrough => Definition.Steps is { Count: > 0 };
    public static IReadOnlyList<ProcessLearningEntry> From(ProcessRegistry registry) => registry.All.Select(definition => definition.Id switch
    {
        "order-to-cash" => new ProcessLearningEntry(definition, "/OrderToCash/Orders/New", "/OrderToCash/Orders/Index",
            "Create sales order", "Open existing sales orders"),
        "procure-to-pay" => new ProcessLearningEntry(definition, "/ProcureToPay/Orders/New", "/ProcureToPay/Orders/Index",
            "Create purchase order", "Open existing purchase orders"),
        "expense-bills" => new ProcessLearningEntry(definition, "/ProcureToPay/Invoices/New", "/ProcureToPay/Invoices/Index",
            "Enter expense bill", "Open vendor invoices"),
        _ => new ProcessLearningEntry(definition)
    }).ToArray();
}
