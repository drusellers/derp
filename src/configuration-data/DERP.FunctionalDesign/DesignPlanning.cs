using System.Text.Json;
using DERP.Configuration;
using DERP.GL;
using DERP.Email;
using DERP.Tax;

namespace DERP.FunctionalDesign;

public sealed record DesignReference(string Kind, string Number, Guid Id, Guid Version, bool IsActive, AccountType? AccountType = null, Guid? CustomerId = null);
public sealed record DesignFacts(string Database, IReadOnlyList<ConfigurationEntry> Configuration, IReadOnlyList<DesignReference> References, IReadOnlyList<string> UsedArAccounts, string Server = "");
public sealed record DesignPlanItem(string QuestionId, string State, string Explanation, string? Target = null, string? ActionLink = null);
public sealed record PlannedSetting(string QuestionId, string Key, string Value, string EnvironmentName, string Action,
    string? BeforeScopedValue, string? BeforeEffectiveValue, string? BeforeSourceEnvironment, Guid? ScopedVersion);
public sealed record DesignPlan(Guid SessionId, Guid SessionVersion, string DefinitionHash, string Database, string EnvironmentName,
    string Fingerprint, bool CanApply, string Assurance, IReadOnlyList<DesignPlanItem> Items, IReadOnlyList<PlannedSetting> Changes,
    IReadOnlyList<DesignReference> References, DateTimeOffset EvaluatedAt)
{
    public string Server { get; init; } = "";
}

/// <summary>Whitelisted binding v1. Definitions cannot name arbitrary settings, run scripts or bypass domain setup.</summary>
public static class DesignBindings
{
    private static readonly IReadOnlyDictionary<string, (string Key, AccountType Type)> roles = new Dictionary<string, (string, AccountType)>
    {
        ["sales-ar"] = ("Sales:Accounts:Receivables", AccountType.Asset), ["sales-revenue"] = ("Sales:Accounts:Revenue", AccountType.Revenue),
        ["sales-cash"] = ("Sales:Accounts:Cash", AccountType.Asset), ["sales-shipping"] = ("Sales:Accounts:ShippingRevenue", AccountType.Revenue),
        ["sales-tax"] = ("Sales:Accounts:TaxPayable", AccountType.Liability)
    };
    public static IReadOnlyList<string> ConfigurationKeys => roles.Values.Select(r => r.Key)
        .Concat(["Tax:Stub:Rates", "Tax:Stub:ShippingTaxable", "Purchasing:Accounts:Cash"]).ToArray();
    public static IReadOnlyList<string> ConfigurationKeysFor(DesignDefinition definition) => definition.Header.Id == "email-sending"
        ? [EmailOptions.ProviderKey, EmailOptions.DirectoryKey] : ConfigurationKeys;
    public static bool Known(string binding) => roles.ContainsKey(binding) || binding is "email-provider" or "email-directory" or "review-note" or "intended-use" or "chart-loaded" or "manual-shipping" or "customer-ship-to" or "tax-provider" or "stub-rates" or "shipping-taxable";
    public static bool KindMatches(string binding, string kind) => roles.ContainsKey(binding) ? kind == "reference" : binding switch
    {
        "email-provider" => kind == "single", "email-directory" => kind == "text",
        "review-note" => kind == "essay", "intended-use" => kind == "multiple", "chart-loaded" or "manual-shipping" or "shipping-taxable" => kind == "boolean",
        "customer-ship-to" => kind == "reference", "tax-provider" => kind == "single", "stub-rates" => kind == "json", _ => false
    };
    public static AccountType? ReferenceType(string binding) => roles.TryGetValue(binding, out var role) ? role.Type : null;

    public static DesignPlan Plan(DesignSession session, DesignDefinition definition, DesignFacts facts, DateTimeOffset at)
    {
        var answers = session.Answers().ToDictionary(a => a.QuestionId);
        var active = DesignDocuments.Active(definition, session.Answers());
        var items = new List<DesignPlanItem>();
        var changes = new List<PlannedSetting>();
        ConfigurationEntry? Scoped(string key) => facts.Configuration.SingleOrDefault(e => e.NormalizedKey == DERP.Configuration.ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == session.EnvironmentName);
        ConfigurationEntry? Effective(string key) => facts.Configuration.Where(e => e.NormalizedKey == DERP.Configuration.ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted
            && (e.EnvironmentName == session.EnvironmentName || e.EnvironmentName == "")).OrderByDescending(e => e.EnvironmentName == session.EnvironmentName).FirstOrDefault();
        void Change(DesignQuestion q, string key, string value)
        {
            var scoped = Scoped(key); var effective = Effective(key);
            changes.Add(new(q.Id, key, value, session.EnvironmentName, scoped is null ? "Insert" : !scoped.IsActive || scoped.IsDeleted ? "Restore" : scoped.Value == value ? "Unchanged" : "Update",
                scoped?.Value, effective?.Value, effective?.EnvironmentName, scoped?.Version));
            items.Add(new(q.Id, "ready", "Validated explicit answer maps to this scoped configuration value.", key));
        }
        foreach (var q in definition.Questions)
        {
            if (!active.Contains(q.Id)) { items.Add(new(q.Id, "inactive", "Condition is not satisfied; any retained answer is ignored and no setting is removed.")); continue; }
            if (!answers.TryGetValue(q.Id, out var answer) || answer.Value.ValueKind == JsonValueKind.Null)
            { items.Add(new(q.Id, q.Required ? "unanswered" : "optional", "No decided answer.")); continue; }
            if (roles.TryGetValue(q.Binding, out var role))
            {
                var number = answer.Value.GetString()!;
                var account = facts.References.SingleOrDefault(r => r.Kind == "gl-account" && r.Number == number);
                if (account is null || !account.IsActive || account.AccountType != role.Type)
                    items.Add(new(q.Id, "blocked", $"Load/create an active {role.Type} account with exact number '{number}', then refresh the plan.", role.Key, "/finance/accounts"));
                else Change(q, role.Key, number);
                continue;
            }
            switch (q.Binding)
            {
                case "email-provider":
                    var provider = answer.Value.GetString();
                    if (EmailOptions.ValidProvider(provider)) Change(q, EmailOptions.ProviderKey, provider!);
                    else items.Add(new(q.Id, "blocked", "SMTP is not implemented. Record intent only; no provider setting is written."));
                    break;
                case "email-directory":
                    var directory = answer.Value.GetString();
                    if (EmailOptions.ValidDirectory(directory)) Change(q, EmailOptions.DirectoryKey, directory!);
                    else items.Add(new(q.Id, "blocked", "Supply an absolute, single-line directory (at most 4096 characters). Verify runtime mount and write access separately.", "Email:Directory"));
                    break;
                case "review-note":
                    items.Add(new(q.Id, answer.Reviewed && !string.IsNullOrWhiteSpace(answer.Notes) ? "decision" : "manual-review",
                        "Retained essay only. Explicit review with rationale is required; it never becomes guessed configuration.")); break;
                case "intended-use":
                    items.Add(new(q.Id, answer.Value.EnumerateArray().Any(v => v.GetString() == "live-tax-required") ? "blocked" : "decision",
                        "Only sandbox/simulated tax is supported by this definition. Live-tax requirements need an implemented adapter and a new reviewed design.")); break;
                case "chart-loaded":
                    items.Add(new(q.Id, answer.Value.GetBoolean() ? "decision" : "blocked", "Load/maintain the chart using DataLoader or GL setup; account selections are independently validated.", null, "/finance/accounts")); break;
                case "manual-shipping":
                    items.Add(new(q.Id, "decision", "Records workflow intent and controls follow-up questions; does not disable commands, alter orders or invent a feature-toggle key.")); break;
                case "customer-ship-to":
                    var customer = facts.References.SingleOrDefault(r => r.Kind == "customer" && r.Number == answer.Value.GetString());
                    var ready = customer is { IsActive: true } && facts.References.Any(r => r.Kind == "ship-to" && r.CustomerId == customer.Id && r.IsActive);
                    items.Add(new(q.Id, ready ? "ready" : "blocked", "The selected sample customer must exist, be active and have an active ship-to. This does not certify every customer.", null,
                        customer is null ? "/master-data/customers" : $"/master-data/customers/{customer.Id}/addresses")); break;
                case "tax-provider":
                    items.Add(new(q.Id, answer.Value.GetString() == "stub" ? "decision" : "blocked",
                        "Only the built-in stub adapter is supported here. No TaxJar/Avalara provider-selection key is written; runtime composition must be independently verified.")); break;
                case "stub-rates":
                    try
                    {
                        var rates = JsonSerializer.Deserialize<StubTaxRate[]>(answer.Value.GetRawText(), DesignDocuments.Json) ?? throw new ArgumentException("Supply a rate array.");
                        if (rates.Any(r => r is null || string.IsNullOrWhiteSpace(r.Jurisdiction) || string.IsNullOrWhiteSpace(r.TaxType) || r.Jurisdiction.Length > 200 || r.TaxType.Length > 100
                            || r.Rate < 0 || r.Rate > 1 || decimal.Round(r.Rate, 8) != r.Rate) || rates.Select(r => (r.Jurisdiction, r.TaxType)).Distinct().Count() != rates.Length)
                            throw new ArgumentException("Invalid or duplicate simulated rates.");
                        Change(q, "Tax:Stub:Rates", JsonSerializer.Serialize(rates, DesignDocuments.Json));
                    }
                    catch (Exception ex) when (ex is JsonException or ArgumentException) { items.Add(new(q.Id, "blocked", "Explicit simulated rates must match the documented jurisdiction/type/rate schema.")); }
                    break;
                case "shipping-taxable": Change(q, "Tax:Stub:ShippingTaxable", answer.Value.GetBoolean() ? "true" : "false"); break;
            }
        }
        if (definition.Header.Id != "email-sending")
        {
            // Validate the complete post-apply mapping, including inactive-question mappings that are preserved.
            var resolved = roles.Values.Select(role => new { role.Key, role.Type,
                Number = changes.SingleOrDefault(c => c.Key == role.Key)?.Value ?? Effective(role.Key)?.Value.Trim() }).Where(r => !string.IsNullOrWhiteSpace(r.Number)).ToArray();
            if (resolved.Select(r => r.Number).Distinct(StringComparer.Ordinal).Count() != resolved.Length)
                items.Add(new("posting-roles", "blocked", "All configured sales posting roles must be distinct, including preserved optional mappings."));
            foreach (var role in resolved)
                if (!facts.References.Any(r => r.Kind == "gl-account" && r.Number == role.Number && r.IsActive && r.AccountType == role.Type))
                    items.Add(new("posting-roles", "blocked", $"Preserved/proposed mapping {role.Key} must reference an active {role.Type} account.", role.Key, "/finance/accounts"));
            var cash = resolved.SingleOrDefault(r => r.Key == "Sales:Accounts:Cash")?.Number;
            var purchasingCash = Effective("Purchasing:Accounts:Cash")?.Value.Trim();
            if (cash is not null && purchasingCash is not null && cash != purchasingCash)
                items.Add(new("shared-cash", "blocked", "Sales and Purchasing Cash mappings must agree. Resolve Purchasing setup explicitly; this questionnaire does not silently change it."));
            var newAr = resolved.SingleOrDefault(r => r.Key == "Sales:Accounts:Receivables")?.Number;
            if (facts.UsedArAccounts.Any(number => number != newAr))
                items.Add(new("control-account", "blocked", "The existing AR control account has posted activity. Changing it needs an explicit accounting migration/reconciliation plan."));
            if (changes.Any(c => c.Key.StartsWith("Tax:", StringComparison.Ordinal) && c.Action != "Unchanged"))
                items.Add(new("tax-calculation-refresh", "decision", "Tax settings affect subsequent calculations only. Explicitly review/recalculate affected draft orders; accepted orders and posted invoices are not re-rated."));
        }
        var fingerprint = DesignDocuments.Hash(JsonSerializer.Serialize(new
        {
            session.Id, session.Version, session.DefinitionHash, facts.Database, facts.Server, session.EnvironmentName, session.AnswersJson,
            Configuration = facts.Configuration.OrderBy(c => c.NormalizedKey).ThenBy(c => c.EnvironmentName, StringComparer.Ordinal)
                .Select(c => new { c.Id, c.Version, c.NormalizedKey, c.EnvironmentName, c.Value, c.IsActive, c.IsDeleted }),
            References = facts.References.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id).ToArray(), UsedArAccounts = facts.UsedArAccounts.Order(StringComparer.Ordinal).ToArray(), Items = items, Changes = changes
        }, DesignDocuments.Json));
        return new(session.Id, session.Version, definition.Hash, facts.Database, session.EnvironmentName, fingerprint,
            !items.Any(i => i.State is "blocked" or "unanswered" or "manual-review"),
            "Database scope only; not production readiness or effective host verification. Environment/CLI overrides and provider composition can differ.", items, changes, facts.References, at) { Server = facts.Server };
    }
}
