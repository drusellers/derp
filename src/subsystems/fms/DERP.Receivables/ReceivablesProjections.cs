using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class ReceivablesProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("receivables.statement", "Customer statement", ["customers.customers", "receivables.invoices", "receivables.receipts"], "As-of projection; no settlement write.") { Owner = "DERP.Receivables" },
    ]);
}
