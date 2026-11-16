using DERP.GL;

namespace DERP.ProcureToPay;

public sealed record PurchaseInvoiceChargeRole(string Binding, string Key, string Label, AccountType Type);
public sealed record PurchaseInvoiceChargeAccount(string Number, bool IsActive, AccountType Type);

/// <summary>Only actual vendor-billed freight and nonrecoverable tax, expensed at invoice posting.</summary>
public static class PurchaseInvoiceChargesPolicy
{
    public static IReadOnlyList<PurchaseInvoiceChargeRole> Roles { get; } =
    [
        new("purchase-freight-expense", "Purchasing:Accounts:FreightExpense", "Inbound freight expense", AccountType.Expense),
        new("purchase-tax-expense", "Purchasing:Accounts:PurchaseTaxExpense", "Nonrecoverable purchase tax expense", AccountType.Expense)
    ];

    public static IReadOnlyList<string> Errors(IReadOnlyDictionary<string, string> values,
        IReadOnlyList<PurchaseInvoiceChargeAccount> accounts)
    {
        var errors = new List<string>();
        foreach (var role in Roles)
            if (!values.TryGetValue(role.Key, out var number) ||
                !accounts.Any(a => a.Number == number && a.IsActive && a.Type == role.Type))
                errors.Add($"Select an existing active Expense account for {role.Label}.");
        if (Roles.Select(r => values.GetValueOrDefault(r.Key)).Distinct(StringComparer.Ordinal).Count() != Roles.Count)
            errors.Add("Freight and purchase tax must use separate expense accounts.");
        return errors;
    }
}
