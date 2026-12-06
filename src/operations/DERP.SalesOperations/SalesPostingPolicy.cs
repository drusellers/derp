using DERP.GL;

namespace DERP.OrderToCash;

public sealed record SalesPostingRole(string Binding, string Key, string Label, AccountType Type, bool Required);
public sealed record SalesPostingAccount(string Number, bool IsActive, AccountType Type);
public sealed record SalesPostingError(string Id, string Message);

/// <summary>Shared account-selection rules for settings maintenance and guided setup.</summary>
public static class SalesPostingPolicy
{
    public static IReadOnlyList<SalesPostingRole> Roles { get; } =
    [
        new("sales-ar", "Sales:Accounts:Receivables", "Accounts receivable", AccountType.Asset, true),
        new("sales-revenue", "Sales:Accounts:Revenue", "Sales revenue", AccountType.Revenue, true),
        new("sales-cash", "Sales:Accounts:Cash", "Cash / bank", AccountType.Asset, true),
        new("sales-shipping", "Sales:Accounts:ShippingRevenue", "Shipping revenue (optional)", AccountType.Revenue, false),
        new("sales-tax", "Sales:Accounts:TaxPayable", "Tax payable (optional)", AccountType.Liability, false)
    ];

    public static IReadOnlyList<SalesPostingError> Errors(IReadOnlyDictionary<string, string> mappings,
        IReadOnlyList<SalesPostingAccount> accounts, string? purchasingCash, IReadOnlyList<string> usedArAccounts)
    {
        var errors = new List<SalesPostingError>();
        var configured = Roles.Where(r => mappings.TryGetValue(r.Key, out var number) && !string.IsNullOrWhiteSpace(number)).ToArray();
        if (configured.Select(r => mappings[r.Key]).Distinct(StringComparer.Ordinal).Count() != configured.Length)
            errors.Add(new("posting-roles", "All configured sales posting roles must be distinct, including optional mappings."));
        foreach (var role in configured)
            if (!accounts.Any(a => a.Number == mappings[role.Key] && a.IsActive && a.Type == role.Type))
                errors.Add(new("posting-roles", $"{role.Label} must reference an active {role.Type} account."));
        var cash = mappings.GetValueOrDefault("Sales:Accounts:Cash");
        if (!string.IsNullOrWhiteSpace(cash) && !string.IsNullOrWhiteSpace(purchasingCash) && cash != purchasingCash)
            errors.Add(new("shared-cash", "Sales and Purchasing Cash mappings must agree. Resolve Purchasing setup explicitly."));
        var ar = mappings.GetValueOrDefault("Sales:Accounts:Receivables");
        if (usedArAccounts.Any(number => number != ar))
            errors.Add(new("control-account", "The existing AR control account has posted activity. Changing it needs an explicit accounting migration/reconciliation plan."));
        return errors;
    }
}
