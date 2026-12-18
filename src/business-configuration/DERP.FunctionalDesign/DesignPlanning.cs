using System.Text.Json;
using DERP.Configuration;
using DERP.GL;
using DERP.Email;
using DERP.Llm;
using DERP.Tax;
using Microsoft.Extensions.Configuration;
using DERP.EventManagement;

namespace DERP.FunctionalDesign;

public sealed record DesignReference(string Kind, string Number, Guid Id, Guid Version, bool IsActive, AccountType? AccountType = null, Guid? CustomerId = null, bool AddressComplete = false, string? AddressFingerprint = null, Guid? WarehouseId = null, Guid? DefaultBinId = null, bool RequirePicking = false, bool RequirePacking = false);
public sealed record DesignFacts(string Database, IReadOnlyList<ConfigurationEntry> Configuration, IReadOnlyList<DesignReference> References, IReadOnlyList<string> UsedArAccounts, string Server = "")
{
    public IReadOnlyDictionary<string, IReadOnlyList<string>> UsedPurchaseControls { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
}
public sealed record DesignPlanItem(string QuestionId, string State, string Explanation, string? Target = null, string? ActionLink = null);
public sealed record ExistingDesignConfiguration(string QuestionId, string? Value, string? SourceEnvironment, bool Completed, string Explanation);
public sealed record PlannedSetting(string QuestionId, string Key, string Value, string EnvironmentName, string Action,
    string? BeforeScopedValue, string? BeforeEffectiveValue, string? BeforeSourceEnvironment, Guid? ScopedVersion);
public sealed record DesignPlan(Guid SessionId, Guid SessionVersion, string DefinitionHash, string Database, string EnvironmentName,
    string Fingerprint, bool CanApply, string Assurance, IReadOnlyList<DesignPlanItem> Items, IReadOnlyList<PlannedSetting> Changes,
    IReadOnlyList<DesignReference> References, DateTimeOffset EvaluatedAt)
{
    public string Server { get; init; } = "";
    public IReadOnlyList<ExistingDesignConfiguration> ExistingConfiguration { get; init; } = [];
}

/// <summary>Whitelisted binding v1. Definitions cannot name arbitrary settings, run scripts or bypass domain setup.</summary>
public static class DesignBindings
{
    private static readonly IReadOnlyDictionary<string, (string Key, AccountType Type)> roles =
        DERP.OrderToCash.SalesPostingPolicy.Roles.Select(r => (r.Binding, r.Key, r.Type))
            .Concat(DERP.ProcureToPay.PurchaseInvoiceChargesPolicy.Roles.Select(r => (r.Binding, r.Key, r.Type)))
            .Concat(DERP.ProcureToPay.PurchasePostingPolicy.Roles.Select(r => (r.Binding, r.Key, r.Type)))
            .ToDictionary(r => r.Binding, r => (r.Key, r.Type));
    public static IReadOnlyList<string> ConfigurationKeys => DERP.OrderToCash.SalesPostingPolicy.Roles.Select(r => r.Key)
        .Concat(["Tax:Stub:Rates", "Tax:Stub:ShippingTaxable", "Purchasing:Accounts:Cash"]).ToArray();
    public static IReadOnlyList<string> ConfigurationKeysFor(DesignDefinition definition) => definition.Header.Id switch
    {
        "event-management" when definition.Header.Version >= 2 => [], // Human-reviewed runtime deployment; never export key material/grants.
        "event-management" => EventWorkerConfiguration.Keys,
        "purchasing-posting" => [.. DERP.ProcureToPay.PurchasePostingPolicy.Roles.Select(r => r.Key), "Sales:Accounts:Cash"],
        "purchase-invoice-charges" => DERP.ProcureToPay.PurchaseInvoiceChargesPolicy.Roles.Select(r => r.Key).ToArray(),
        "ship-via" => [DERP.OrderToCash.ShipViaCatalog.Key, DERP.OrderToCash.ShipViaCatalog.DefaultKey, DERP.OrderToCash.FreightCatalog.Key],
        "freight-carriers" => [DERP.OrderToCash.FreightCatalog.Key, DERP.OrderToCash.FreightOptions.ServiceKey, DERP.OrderToCash.ShipViaCatalog.Key, DERP.OrderToCash.ShipViaCatalog.DefaultKey],
        "simulated-freight" => [.. ConfigurationKeys, .. DERP.OrderToCash.FreightOptions.Keys],
        "fedex-sandbox-setup" or "erp-roles-and-contacts" or "accounting-periods" or "financial-dimensions" or "warehouse-setup" or "warehouse-execution" or "workspace-navigation" => [],
        "email-sending" when definition.Header.Version >= 2 => [EmailOptions.ProviderKey, EmailOptions.DirectoryKey, .. SmtpOptions.Fields.Where(f => f is not ("Password" or "UserName")).Select(SmtpOptions.Key)],
        "email-sending" => [EmailOptions.ProviderKey, EmailOptions.DirectoryKey],
        "simulated-tax-destinations" => [StubTaxOptions.RatesKey, StubTaxOptions.ShippingKey],
        "simulated-tax-exemptions" => [StubTaxOptions.ExemptionsKey],
        "sales-tax-and-posting" when definition.Header.Version >= 2 => [.. ConfigurationKeys, StubTaxOptions.ExemptionsKey],
        // Credentials must never enter exported plans, answers or immutable FDD evidence.
        "llm-configuration" when definition.Header.Version >= 3 => [],
        "llm-configuration" => [LlmOptions.DefaultProviderKey],
        _ => ConfigurationKeys
    };
    public static bool Known(string binding) => roles.ContainsKey(binding) || binding is "event-worker-enabled" or "event-worker-hosting" or "event-worker-actor" or "event-worker-consumers" or "event-worker-bounds" or "warehouse-staging-bin" or "warehouse-picking-policy" or "warehouse-packing-policy" or "warehouse-facility" or "warehouse-default-bin" or "warehouse-allocation-policy" or "warehouse-receiving-policy" or "financial-books" or "functional-currency" or "accounting-basis" or "accounting-calendar" or "accounting-year" or "ship-via-catalog" or "ship-via-default" or "freight-catalog" or "freight-catalog-default" or "freight-provider" or "freight-origin" or "freight-service" or "role-contact-name" or "role-contact-email" or "llm-default-provider" or "llm-policy-decision" or "email-provider" or "email-directory" or "email-smtp-host" or "email-smtp-port" or "email-smtp-security" or "email-smtp-authentication" or "email-smtp-from" or "email-smtp-timeout" or "email-smtp-ready" or "review-note" or "intended-use" or "chart-loaded" or "manual-shipping" or "customer-ship-to" or "tax-provider" or "stub-rates" or "shipping-taxable" or "stub-exemptions";
    public static bool KindMatches(string binding, string kind) => roles.ContainsKey(binding) ? kind == "reference" : binding switch
    {
        "event-worker-enabled" => kind == "boolean", "event-worker-hosting" or "event-worker-consumers" => kind == "single",
        "event-worker-actor" => kind == "text", "event-worker-bounds" => kind == "json",
        "warehouse-facility" or "warehouse-default-bin" or "warehouse-staging-bin" => kind == "reference",
        "warehouse-allocation-policy" or "warehouse-receiving-policy" or "warehouse-picking-policy" or "warehouse-packing-policy" => kind == "single",
        "financial-books" => kind == "boolean", "functional-currency" or "accounting-basis" => kind == "single",
        "accounting-calendar" => kind == "single", "accounting-year" => kind == "text",
        "ship-via-catalog" => kind == "json", "ship-via-default" => kind == "text",
        "freight-catalog" => kind == "json", "freight-catalog-default" => kind == "text",
        "freight-provider" or "freight-service" => kind == "single",
        "freight-origin" => kind == "reference",
        "role-contact-name" or "role-contact-email" => kind == "text",
        "llm-default-provider" or "llm-policy-decision" => kind == "single",
        "email-provider" or "email-smtp-security" or "email-smtp-authentication" => kind == "single",
        "email-smtp-ready" => kind == "boolean",
        "email-directory" or "email-smtp-host" or "email-smtp-port" or "email-smtp-from" or "email-smtp-timeout" => kind == "text",
        "review-note" => kind == "essay", "intended-use" => kind == "multiple", "chart-loaded" or "manual-shipping" or "shipping-taxable" => kind == "boolean",
        "customer-ship-to" => kind == "reference", "tax-provider" => kind == "single", "stub-rates" or "stub-exemptions" => kind == "json", _ => false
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
        var existingConfiguration = definition.Questions.Where(q => roles.ContainsKey(q.Binding)).Select(q =>
        {
            var role = roles[q.Binding];
            var entry = Effective(role.Key);
            var number = entry?.Value.Trim();
            var account = facts.References.SingleOrDefault(r => r.Kind == "gl-account" && r.Number == number);
            var explanation = account is null || !account.IsActive || account.AccountType != role.Type
                ? $"Select an existing active {role.Type} account."
                : definition.Questions.Where(other => roles.ContainsKey(other.Binding)).Select(other => roles[other.Binding])
                    .Any(other => other.Key != role.Key && Effective(other.Key)?.Value.Trim() == number)
                    ? "This account is assigned to another posting role; posting roles must be distinct."
                : q.Binding == "sales-cash" && !string.IsNullOrWhiteSpace(Effective("Purchasing:Accounts:Cash")?.Value)
                    && Effective("Purchasing:Accounts:Cash")!.Value.Trim() != number
                    ? "Sales and Purchasing Cash mappings must agree."
                : q.Binding == "sales-ar" && facts.UsedArAccounts.Any(used => used != number)
                    ? "The AR control account differs from posted activity; an accounting migration/reconciliation plan is required."
                : null;
            return new ExistingDesignConfiguration(q.Id, number, entry?.EnvironmentName, explanation is null,
                explanation ?? "Existing database mapping validated against current GL data. No interview answer or human review was inferred.");
        }).ToArray();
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
            {
                var existing = existingConfiguration.SingleOrDefault(c => c.QuestionId == q.Id);
                items.Add(existing is { Completed: true }
                    ? new(q.Id, "completed", existing.Explanation, roles[q.Binding].Key)
                    : new(q.Id, q.Required ? "unanswered" : "optional", existing?.Explanation ?? "No decided answer."));
                continue;
            }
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
                case "event-worker-enabled":
                case "event-worker-hosting":
                case "event-worker-actor":
                case "event-worker-consumers":
                case "event-worker-bounds":
                    try
                    {
                        var configuration = new ConfigurationBuilder().AddInMemoryCollection(EventWorkerConfiguration.Keys.Select(key => new KeyValuePair<string, string?>(key, Effective(key)?.Value)).Where(pair => pair.Value is not null)).Build();
                        using var lifetime = configuration as IDisposable;
                        var check = EventWorkerConfiguration.Check(q.Binding, answer.Value, EventWorkerConfiguration.Read(configuration));
                        items.Add(new(q.Id, check.Matches ? "completed" : "blocked", check.Explanation, check.Target, "/administration/events"));
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or JsonException or OverflowException)
                    { items.Add(new(q.Id, "blocked", "Use the exact owner-validated deployment settings and one complete bounded policy object. No configuration or privilege change is inferred.", "Events:Worker", "/administration/events")); }
                    break;
                case "warehouse-facility":
                    var facility = facts.References.SingleOrDefault(r => r.Kind == "warehouse" && r.Number == answer.Value.GetString());
                    var ownedDefault = facility is null ? null : facts.References.SingleOrDefault(r => r.Kind == "warehouse-bin" && r.Id == facility.DefaultBinId && r.WarehouseId == facility.Id);
                    items.Add(new(q.Id, facility is { IsActive: true } && ownedDefault is { IsActive: true } ? "ready" : "blocked",
                        facility is { IsActive: true } && ownedDefault is { IsActive: true }
                            ? "Active warehouse and active owned default bin exist. No master records or defaults will be changed."
                            : "Create/activate the warehouse and its owned default bin, then refresh the plan.",
                        null, facility is null ? "/warehouse/warehouses" : $"/warehouse/warehouses/{facility.Id}/bins"));
                    break;
                case "warehouse-default-bin":
                    var facilityQuestion = definition.Questions.Single(p => p.Binding == "warehouse-facility");
                    var selectedCode = answers.TryGetValue(facilityQuestion.Id, out var selectedAnswer) ? selectedAnswer.Value.GetString() : null;
                    var selectedFacility = facts.References.SingleOrDefault(r => r.Kind == "warehouse" && r.Number == selectedCode);
                    var selectedBin = facts.References.SingleOrDefault(r => r.Kind == "warehouse-bin" && r.Number == answer.Value.GetString());
                    var defaultReady = selectedFacility is { IsActive: true } && selectedBin is { IsActive: true }
                        && selectedBin.WarehouseId == selectedFacility.Id && selectedBin.Id == selectedFacility.DefaultBinId;
                    items.Add(new(q.Id, defaultReady ? "ready" : "blocked", defaultReady
                        ? "The selected bin is the active owned default. Applying this review does not move stock or change that default."
                        : "Choose the selected warehouse's actual active default bin as WAREHOUSE/BIN. Change the default in bin maintenance, not in this interview.",
                        null, selectedFacility is null ? "/warehouse/warehouses" : $"/warehouse/warehouses/{selectedFacility.Id}/bins"));
                    break;
                case "warehouse-picking-policy":
                case "warehouse-packing-policy":
                    var executionFacilityQuestion = definition.Questions.Single(p => p.Binding == "warehouse-facility");
                    var executionCode = answers.TryGetValue(executionFacilityQuestion.Id, out var executionAnswer) ? executionAnswer.Value.GetString() : null;
                    var executionFacility = facts.References.SingleOrDefault(r => r.Kind == "warehouse" && r.Number == executionCode);
                    var desiredRequired = answer.Value.GetString() == "required";
                    var supportedPolicy = answer.Value.GetString() is "required" or "optional";
                    var matchesPolicy = executionFacility is { IsActive: true } && supportedPolicy
                        && (q.Binding == "warehouse-picking-policy" ? executionFacility.RequirePicking : executionFacility.RequirePacking) == desiredRequired;
                    items.Add(new(q.Id, matchesPolicy ? "ready" : "blocked",
                        matchesPolicy ? "The warehouse's current execution policy matches this answer. No policy change is inferred."
                            : "Save the selected picking and packing requirements in warehouse execution policy, then refresh this review.",
                        q.Binding == "warehouse-picking-policy" ? "warehouse.warehouses.require_picking" : "warehouse.warehouses.require_packing", "/warehouse/work"));
                    break;
                case "warehouse-staging-bin":
                    var stagingFacilityQuestion = definition.Questions.Single(p => p.Binding == "warehouse-facility");
                    var stagingCode = answers.TryGetValue(stagingFacilityQuestion.Id, out var stagingAnswer) ? stagingAnswer.Value.GetString() : null;
                    var stagingFacility = facts.References.SingleOrDefault(r => r.Kind == "warehouse" && r.Number == stagingCode);
                    var stagingBin = facts.References.SingleOrDefault(r => r.Kind == "warehouse-bin" && r.Number == answer.Value.GetString());
                    items.Add(new(q.Id, stagingFacility is { IsActive: true } && stagingBin is { IsActive: true } && stagingBin.WarehouseId == stagingFacility.Id ? "ready" : "blocked",
                        "Choose an active bin owned by the selected warehouse. Each pick shipment chooses its staging bin explicitly; this review creates no default.", null, "/warehouse/work"));
                    break;
                case "warehouse-allocation-policy":
                    items.Add(new(q.Id, answer.Value.GetString() == "manual" ? "decision" : "blocked",
                        "Only manual bin allocation is implemented. Shipments consume grants; cancellation and warehouse changes require explicit release. No policy switch is written."));
                    break;
                case "warehouse-receiving-policy":
                    items.Add(new(q.Id, answer.Value.GetString() == "direct-bins" ? "decision" : "blocked",
                        "Only direct receiving into storage bins is implemented. Split bins retain one commercial receipt line and accrual extension. No putaway tasks or settings are created."));
                    break;
                case "financial-books":
                    var configuredBooks = facts.References.Count(r => r.Kind == "financial-ledger" && r.Number == "USD:Accrual" && r.IsActive) == 1
                        && facts.References.Count(r => r.Kind == "financial-legal-entity" && r.IsActive) == 1;
                    items.Add(new(q.Id, answer.Value.GetBoolean() && configuredBooks ? "ready" : "blocked",
                        configuredBooks ? "Explicit USD accrual books exist; confirmation records reviewed intent only."
                            : "Initialize financial books before reviewing fiscal setup. This interview creates no financial records.", null, "/finance/books"));
                    break;
                case "functional-currency":
                case "accounting-basis":
                    var supportedBooks = answer.Value.GetString() == (q.Binding == "functional-currency" ? "usd" : "accrual");
                    items.Add(new(q.Id, supportedBooks ? "decision" : "blocked",
                        "V1 supports USD accrual books only. This answer does not change ledger configuration or certify accounting policy."));
                    break;
                case "accounting-calendar":
                    items.Add(new(q.Id, answer.Value.GetString() == "calendar-months" ? "decision" : "blocked",
                        "Only January–December with twelve calendar months is supported. This records intent, not a configuration override."));
                    break;
                case "accounting-year":
                    var validYear = int.TryParse(answer.Value.GetString(), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var year) && year is >= 1 and <= 9999;
                    var months = facts.References.Where(r => r.Kind == "accounting-period" && r.Number.StartsWith($"{year:D4}-", StringComparison.Ordinal)).ToArray();
                    var complete = validYear && Enumerable.Range(1, 12).All(month => months.Count(r => r.Number == $"{year:D4}-{month:D2}") == 1);
                    items.Add(new(q.Id, complete ? "ready" : "blocked", complete
                        ? "All twelve periods exist. Closed months remain closed; this does not certify posting readiness or reconciliation."
                        : validYear ? $"Create year {year} at Finance → Accounting periods or run 'gl period create-year --year {year} --command-id <UUID>', then refresh this plan."
                            : "Enter a year from 1 to 9999 using digits only.", null, "/finance/periods"));
                    break;
                case "ship-via-catalog":
                    try
                    {
                        var policies = DERP.OrderToCash.ShipViaCatalog.Parse(answer.Value.GetRawText());
                        Change(q, DERP.OrderToCash.ShipViaCatalog.Key, JsonSerializer.Serialize(policies, DERP.OrderToCash.FreightCatalog.Json));
                    }
                    catch (ArgumentException ex) { items.Add(new(q.Id, "blocked", ex.Message)); }
                    break;
                case "ship-via-default":
                    Change(q, DERP.OrderToCash.ShipViaCatalog.DefaultKey, answer.Value.GetString()!);
                    break;
                case "freight-catalog":
                    try
                    {
                        var carriers = DERP.OrderToCash.FreightCatalog.Parse(answer.Value.GetRawText());
                        Change(q, DERP.OrderToCash.FreightCatalog.Key, JsonSerializer.Serialize(carriers, DERP.OrderToCash.FreightCatalog.Json));
                    }
                    catch (ArgumentException ex) { items.Add(new(q.Id, "blocked", ex.Message)); }
                    break;
                case "freight-catalog-default":
                    try
                    {
                        var catalogJson = changes.SingleOrDefault(c => c.Key == DERP.OrderToCash.FreightCatalog.Key)?.Value
                            ?? Effective(DERP.OrderToCash.FreightCatalog.Key)?.Value;
                        var selected = DERP.OrderToCash.FreightCatalog.Service(DERP.OrderToCash.FreightCatalog.Parse(catalogJson), answer.Value.GetString()!);
                        Change(q, DERP.OrderToCash.FreightOptions.ServiceKey, selected.Id);
                    }
                    catch (ArgumentException ex) { items.Add(new(q.Id, "blocked", ex.Message)); }
                    break;
                case "freight-provider":
                    items.Add(new(q.Id, answer.Value.GetString() == "simulated" ? "decision" : "blocked",
                        "Only simulated fixed freight is installed. FedEx, USPS and UPS are future intentions, not activated adapters. No provider key is written."));
                    break;
                case "freight-origin":
                    var origin = facts.References.SingleOrDefault(r => r.Kind == "warehouse" && r.Number == answer.Value.GetString());
                    if (origin is { IsActive: true, AddressComplete: true })
                        Change(q, DERP.OrderToCash.FreightOptions.OriginKey, origin.Id.ToString());
                    else items.Add(new(q.Id, "blocked", "Choose an active warehouse with a complete postal address. Maintain the warehouse, then refresh this plan.",
                        DERP.OrderToCash.FreightOptions.OriginKey, origin is null ? "/warehouse/warehouses" : $"/warehouse/warehouses/{origin.Id}"));
                    break;
                case "freight-service":
                    try
                    {
                        var service = DERP.OrderToCash.FreightCatalog.Service(
                            DERP.OrderToCash.FreightCatalog.Parse(Effective(DERP.OrderToCash.FreightCatalog.Key)?.Value), answer.Value.GetString()!);
                        Change(q, DERP.OrderToCash.FreightOptions.ServiceKey, service.Id);
                    }
                    catch (ArgumentException ex) { items.Add(new(q.Id, "blocked", ex.Message)); }
                    break;
                case "role-contact-name":
                case "role-contact-email":
                    var contact = answer.Value.GetString()!;
                    var validContact = q.Binding == "role-contact-name"
                        ? contact.Trim().Length is > 0 and <= 200
                        : contact.Length <= 254 && global::System.Net.Mail.MailAddress.TryCreate(contact, out var address)
                            && address.Address == contact && address.Host.Contains('.');
                    items.Add(new(q.Id, validContact ? "decision" : "blocked",
                        validContact ? "Retained business contact only; no user, access grant, email or notification routing is created."
                            : "Supply a name of at most 200 characters or a single valid email address (no display name)."));
                    break;
                case "llm-policy-decision":
                    items.Add(new(q.Id, "decision", "Reviewed intent only: no approval, profile, runtime default or inference is created. Complete explicit configuration in LLM management.", null, "/llm"));
                    break;
                case "llm-default-provider":
                    var llmProvider = answer.Value.GetString();
                    if (LlmOptions.ValidProvider(llmProvider)) Change(q, LlmOptions.DefaultProviderKey, llmProvider!);
                    else items.Add(new(q.Id, "blocked", "Choose a supported legacy provider preference. This does not approve models or set the profile/System One default."));
                    break;
                case "email-provider":
                    var provider = answer.Value.GetString();
                    if (provider == "smtp" && definition.Header.Version == 1)
                        items.Add(new(q.Id, "blocked", "SMTP is not implemented by this historical definition. Use email-sending v2 or Settings → Email."));
                    else if (EmailOptions.ValidProvider(provider)) Change(q, EmailOptions.ProviderKey, provider!);
                    else items.Add(new(q.Id, "blocked", "Choose an implemented email provider."));
                    break;
                case "email-smtp-host": Change(q, SmtpOptions.Key("Host"), answer.Value.GetString()!); break;
                case "email-smtp-port": Change(q, SmtpOptions.Key("Port"), answer.Value.GetString()!); break;
                case "email-smtp-security": Change(q, SmtpOptions.Key("Security"), answer.Value.GetString()!); break;
                case "email-smtp-authentication": Change(q, SmtpOptions.Key("Authentication"), answer.Value.GetString()!); break;
                case "email-smtp-from": Change(q, SmtpOptions.Key("From"), answer.Value.GetString()!); break;
                case "email-smtp-timeout": Change(q, SmtpOptions.Key("TimeoutSeconds"), answer.Value.GetString()!); break;
                case "email-smtp-ready":
                    items.Add(new(q.Id, answer.Value.GetBoolean() ? "decision" : "blocked",
                        "Configure credentials separately in Settings → Email and explicitly send a test. This declaration is not runtime verification.", null, "/settings/email")); break;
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
                        StubTaxOptions.ValidateRates(rates);
                        Change(q, "Tax:Stub:Rates", JsonSerializer.Serialize(rates, DesignDocuments.Json));
                    }
                    catch (Exception ex) when (ex is JsonException or ArgumentException) { items.Add(new(q.Id, "blocked", "Explicit simulated rates must match the documented jurisdiction/type/rate schema.")); }
                    break;
                case "shipping-taxable": Change(q, "Tax:Stub:ShippingTaxable", answer.Value.GetBoolean() ? "true" : "false"); break;
                case "stub-exemptions":
                    try
                    {
                        var exemptions = StubTaxOptions.Parse<StubTaxExemption>(answer.Value.GetRawText());
                        StubTaxOptions.ValidateExemptions(exemptions);
                        if (exemptions.Any(e => !facts.References.Any(r => r.Kind == "customer" && r.Id == e.CustomerId)))
                            throw new ArgumentException("Every exempt customer must exist.");
                        Change(q, StubTaxOptions.ExemptionsKey, JsonSerializer.Serialize(exemptions, DesignDocuments.Json));
                    }
                    catch (ArgumentException) { items.Add(new(q.Id, "blocked", "Supply unique existing customer UUIDs and explicit single-line reasons (up to 500 characters). No customers or certificates are created.")); }
                    break;
            }
        }
        if (definition.Header.Id == "email-sending" && definition.Header.Version >= 2
            && (changes.SingleOrDefault(c => c.Key == EmailOptions.ProviderKey)?.Value ?? Effective(EmailOptions.ProviderKey)?.Value) == "smtp")
        {
            try
            {
                var values = ConfigurationKeysFor(definition).ToDictionary(k => k,
                    k => changes.SingleOrDefault(c => c.Key == k)?.Value ?? Effective(k)?.Value);
                var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
                var smtp = new SmtpOptions();
                config.GetSection("Email:Smtp").Bind(smtp);
                // Credentials are intentionally excluded from FDD facts/evidence. Runtime validates them on send.
                smtp.UserName = "configured-separately"; smtp.Password = "configured-separately";
                smtp.Validate();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            { items.Add(new("smtp-configuration", "blocked", "Supply valid SMTP host, port, TLS, authentication, sender and timeout settings. Credentials belong only in Settings → Email.")); }
        }
        if (definition.Header.Id is not ("fedex-sandbox-setup" or "event-management" or "erp-roles-and-contacts" or "email-sending" or "llm-configuration" or "simulated-tax-exemptions" or "ship-via" or "freight-carriers" or "purchase-invoice-charges" or "purchasing-posting" or "accounting-periods" or "financial-dimensions" or "warehouse-setup" or "warehouse-execution" or "workspace-navigation"))
        {
            // Validate the complete post-apply mapping, including inactive-question mappings that are preserved.
            var resolved = roles.Values.Select(role => new { role.Key, role.Type,
                Number = changes.SingleOrDefault(c => c.Key == role.Key)?.Value ?? Effective(role.Key)?.Value.Trim() }).Where(r => !string.IsNullOrWhiteSpace(r.Number)).ToArray();
            var mappingErrors = DERP.OrderToCash.SalesPostingPolicy.Errors(
                resolved.ToDictionary(r => r.Key, r => r.Number!),
                facts.References.Where(r => r.Kind == "gl-account" && r.AccountType is not null)
                    .Select(r => new DERP.OrderToCash.SalesPostingAccount(r.Number, r.IsActive, r.AccountType!.Value)).ToArray(),
                Effective("Purchasing:Accounts:Cash")?.Value.Trim(), facts.UsedArAccounts);
            foreach (var error in mappingErrors)
                items.Add(new(error.Id, "blocked", error.Message));
            if (changes.Any(c => c.Key.StartsWith("Tax:", StringComparison.Ordinal) && c.Action != "Unchanged"))
                items.Add(new("tax-calculation-refresh", "decision", "Tax settings affect subsequent calculations only. Explicitly review/recalculate affected draft orders; accepted orders and posted invoices are not re-rated."));
        }
        if (definition.Header.Id == "freight-carriers" && Effective(DERP.OrderToCash.ShipViaCatalog.Key) is { } savedShipVia)
        {
            try
            {
                var proposedCarriers = changes.SingleOrDefault(c => c.Key == DERP.OrderToCash.FreightCatalog.Key)?.Value
                    ?? Effective(DERP.OrderToCash.FreightCatalog.Key)?.Value;
                DERP.OrderToCash.ShipViaCatalog.ValidateSetup(DERP.OrderToCash.ShipViaCatalog.Parse(savedShipVia.Value),
                    DERP.OrderToCash.FreightCatalog.Parse(proposedCarriers),
                    Effective(DERP.OrderToCash.ShipViaCatalog.DefaultKey)?.Value ?? DERP.OrderToCash.ShipViaCatalog.DefaultId);
            }
            catch (ArgumentException ex) { items.Add(new("ship-via-eligibility", "blocked", ex.Message, null, "/settings/ship-via")); }
        }
        if (definition.Header.Id == "ship-via")
        {
            try
            {
                string? Proposed(string key) => changes.SingleOrDefault(c => c.Key == key)?.Value ?? Effective(key)?.Value;
                DERP.OrderToCash.ShipViaCatalog.ValidateSetup(
                    DERP.OrderToCash.ShipViaCatalog.Parse(Proposed(DERP.OrderToCash.ShipViaCatalog.Key)),
                    DERP.OrderToCash.FreightCatalog.Parse(Effective(DERP.OrderToCash.FreightCatalog.Key)?.Value),
                    Proposed(DERP.OrderToCash.ShipViaCatalog.DefaultKey) ?? DERP.OrderToCash.ShipViaCatalog.DefaultId);
            }
            catch (ArgumentException ex) { items.Add(new("ship-via-routing", "blocked", ex.Message, null, "/settings/ship-via")); }
        }
        if (definition.Header.Id == "purchasing-posting")
        {
            var values = DERP.ProcureToPay.PurchasePostingPolicy.Roles.ToDictionary(r => r.Key,
                r => changes.SingleOrDefault(c => c.Key == r.Key)?.Value ?? Effective(r.Key)?.Value.Trim() ?? "");
            var errors = DERP.ProcureToPay.PurchasePostingPolicy.Errors(values,
                facts.References.Where(r => r.Kind == "gl-account" && r.AccountType is not null)
                    .Select(r => new DERP.ProcureToPay.PurchasePostingAccount(r.Number, r.IsActive, r.AccountType!.Value)).ToArray(),
                Effective("Sales:Accounts:Cash")?.Value.Trim(), facts.UsedPurchaseControls);
            foreach (var error in errors) items.Add(new("purchase-posting-accounts", "blocked", error, null, "/settings/purchase-posting"));
        }
        if (definition.Header.Id == "purchase-invoice-charges")
        {
            var values = DERP.ProcureToPay.PurchaseInvoiceChargesPolicy.Roles.ToDictionary(r => r.Key,
                r => changes.SingleOrDefault(c => c.Key == r.Key)?.Value ?? Effective(r.Key)?.Value.Trim() ?? "");
            var errors = DERP.ProcureToPay.PurchaseInvoiceChargesPolicy.Errors(values,
                facts.References.Where(r => r.Kind == "gl-account" && r.AccountType is not null)
                    .Select(r => new DERP.ProcureToPay.PurchaseInvoiceChargeAccount(r.Number, r.IsActive, r.AccountType!.Value)).ToArray());
            foreach (var error in errors) items.Add(new("purchase-charge-accounts", "blocked", error, null, "/settings/purchase-invoices"));
        }
        var fingerprint = DesignDocuments.Hash(JsonSerializer.Serialize(new
        {
            session.Id, session.Version, session.DefinitionHash, facts.Database, facts.Server, session.EnvironmentName, session.AnswersJson,
            Configuration = facts.Configuration.OrderBy(c => c.NormalizedKey).ThenBy(c => c.EnvironmentName, StringComparer.Ordinal)
                .Select(c => new { c.Id, c.Version, c.NormalizedKey, c.EnvironmentName, c.Value, c.IsActive, c.IsDeleted }),
            References = facts.References.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Id).ToArray(), UsedArAccounts = facts.UsedArAccounts.Order(StringComparer.Ordinal).ToArray(), UsedPurchaseControls = facts.UsedPurchaseControls.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new { p.Key, Values = p.Value.Order(StringComparer.Ordinal).ToArray() }), Items = items, Changes = changes
        }, DesignDocuments.Json));
        return new(session.Id, session.Version, definition.Hash, facts.Database, session.EnvironmentName, fingerprint,
            !items.Any(i => i.State is "blocked" or "unanswered" or "manual-review"),
            "Database scope only; not production readiness or effective host verification. Environment/CLI overrides and provider composition can differ.", items, changes, facts.References, at) { Server = facts.Server, ExistingConfiguration = existingConfiguration };
    }
}
