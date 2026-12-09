using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class PayablesProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("payables.statement", "Vendor statement", ["vendors.vendors", "payables.invoices", "payables.payments"], "As-of projection; no settlement write.") { Owner = "DERP.Payables" },
        new ResourceProjectionDefinition("payables.bill-options", "Expense bill choices", ["vendors.vendors", "gl.accounts"], "Authorized current vendor/expense-account choices.") { Owner = "DERP.Payables" },
        new ResourceProjectionDefinition("payables.posting-preview", "Vendor invoice posting preview", ["payables.invoices", "purchasing.receipts", "gl.accounts", "gl.periods"], "Reads eligibility; does not reserve or post.") { Owner = "DERP.Payables" },
    ]);
}
