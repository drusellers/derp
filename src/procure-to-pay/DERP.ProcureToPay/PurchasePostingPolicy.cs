using DERP.GL;

namespace DERP.ProcureToPay;

public sealed record PurchasePostingRole(string Binding, string Key, string Label, AccountType Type, bool Required = true);
public sealed record PurchasePostingAccount(string Number, bool IsActive, AccountType Type);

/// <summary>Account rules shared by purchasing settings and reviewed guided setup.</summary>
public static class PurchasePostingPolicy
{
    public static IReadOnlyList<PurchasePostingRole> Roles { get; } =
    [
        new("purchase-inventory", "Purchasing:Accounts:Inventory", "Inventory", AccountType.Asset),
        new("purchase-accrual", "Purchasing:Accounts:ReceivedNotInvoiced", "Received not invoiced", AccountType.Liability),
        new("purchase-ap", "Purchasing:Accounts:Payables", "Accounts payable", AccountType.Liability),
        new("purchase-cash", "Purchasing:Accounts:Cash", "Cash / bank", AccountType.Asset)
    ];

    public static IReadOnlyList<string> Errors(IReadOnlyDictionary<string, string> mappings,
        IReadOnlyList<PurchasePostingAccount> accounts, string? salesCash,
        IReadOnlyDictionary<string, IReadOnlyList<string>> usedControls)
    {
        var errors = new List<string>();
        var configured = Roles.Where(r => mappings.TryGetValue(r.Key, out var value) && !string.IsNullOrWhiteSpace(value)).ToArray();
        if (configured.Select(r => mappings[r.Key]).Distinct(StringComparer.Ordinal).Count() != configured.Length)
            errors.Add("All purchasing posting roles must use distinct accounts.");
        foreach (var role in configured)
            if (!accounts.Any(a => a.Number == mappings[role.Key] && a.IsActive && a.Type == role.Type))
                errors.Add($"{role.Label} must reference an active {role.Type} account.");
        var cash = mappings.GetValueOrDefault("Purchasing:Accounts:Cash");
        if (!string.IsNullOrWhiteSpace(cash) && !string.IsNullOrWhiteSpace(salesCash) && cash != salesCash)
            errors.Add("Sales and Purchasing Cash mappings must agree. Resolve Sales setup explicitly.");
        foreach (var role in Roles.Where(r => r.Key != "Purchasing:Accounts:Cash"))
            if (usedControls.TryGetValue(role.Key, out var used) && used.Any(number => number != mappings.GetValueOrDefault(role.Key)))
                errors.Add($"The existing {role.Label} control account has posted activity. Changing it needs an explicit accounting migration/reconciliation plan.");
        return errors;
    }
}
