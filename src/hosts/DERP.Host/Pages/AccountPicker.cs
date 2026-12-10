using DERP.GL;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages;

public sealed record AccountPicker(string Role, string Label, AccountType Type,
    IEnumerable<SelectListItem> Accounts, string? Selected, AccountCreationInput Creation, bool Required = true, string? FieldKey = null)
{
    public string? Semantic(string suffix) => FieldKey is null ? null : FieldKey + suffix;
}

public sealed class AccountCreationInput
{
    public string Mode { get; set; } = "select";
    public string? Number { get; set; }
    public string? Name { get; set; }

    public static IReadOnlyDictionary<string, AccountCreation> Requests(
        IReadOnlyDictionary<string, AccountCreationInput>? inputs, string prefix)
    {
        if (inputs is null) return new Dictionary<string, AccountCreation>();
        if (inputs.Values.Any(v => v is not null && v.Mode is not ("select" or "create")))
            throw new ArgumentException("Choose select existing or create new.");
        return inputs.Where(p => p.Value?.Mode == "create").ToDictionary(
            p => prefix + ":Accounts:" + p.Key, p => new AccountCreation(p.Value.Number ?? "", p.Value.Name ?? ""));
    }
}

public static class AccountNumberGuidance
{
    public static string For(AccountType type) => type switch
    {
        AccountType.Asset => "1000–1999 · Assets",
        AccountType.Liability => "2000–2999 · Liabilities",
        AccountType.Equity => "3000–3999 · Equity",
        AccountType.Revenue => "4000–4999 · Revenue; 7000–7999 · Other income",
        AccountType.Expense => "5000–5999 · Cost of goods sold; 6000–6999 · Operating expenses; 7000–7999 · Other expenses; 8000–8999 · Taxes / non-operating expenses",
        _ => ""
    };
}
