using DERP.Abstractions.Modules;
using DERP.OrderToCash;

namespace DERP.ModuleDeclarations;

internal static class SalesOperationsSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } = SalesPostingPolicy.Roles.Select(role =>
        new ModuleSettingDefinition(role.Key, role.Label, "string (GL account number)",
            "Posting account for the " + role.Label + " role.",
            ModuleSettingKind.Configuration, "Global / environment", "Not set",
            (role.Required ? "Required. " : "Optional; required when posting the corresponding nonzero charge. ")
                + "Active " + role.Type + " account; configured roles must be distinct. Cash must agree with Purchasing. An AR control account with posted activity requires an explicit migration/reconciliation plan to change.",
            "Settings → Sales posting accounts"))
        .Concat(new ModuleSettingDefinition[]
        {
            new(FreightOptions.OriginKey, "Default origin warehouse", "UUID (warehouse)",
                "Default origin used when quoting outbound freight; individual orders can override it.",
                ModuleSettingKind.Configuration, "Global / environment", "Not set",
                "Active warehouse with a complete postal address.", "Settings → Freight"),
            new(FreightOptions.ServiceKey, "Default carrier service", "string (service ID)",
                "Default demo service selection for outbound freight.",
                ModuleSettingKind.Configuration, "Global / environment", SimulatedFreightProvider.DefaultService,
                "Must identify an active service on an active carrier.", "Settings → Freight"),
            new(FreightCatalog.Key, "Demo carriers and service levels", "JSON array of FreightCarrier",
                "Catalog of carrier IDs/names and levels with id, name, calendarDays, amount and isActive; simulated fixed USD charges, not live carrier rates.",
                ModuleSettingKind.Configuration, "Global / environment", "Built-in Demo Express and Demo Postal offerings",
                "1–20 carriers, each with 1–20 levels; globally unique service IDs. Nonnegative amounts with two decimals; transit days 1–365 or null. At least one active carrier/service.",
                "Settings → Freight"),
            new(ShipViaCatalog.Key, "Ship Via policies", "JSON array of ShipViaPolicy",
                "Delivery requirements with id, name, maximumCalendarDays, allowedServiceIds and isActive. Resolves to the cheapest eligible demo service.",
                ModuleSettingKind.Configuration, "Global / environment", "Built-in Standard, Two Day and Next Day policies",
                "1–50 policies; maximum 1–365 calendar days. Allowed services must exist; every active policy needs an eligible active service.",
                "Settings → Ship Via"),
            new(ShipViaCatalog.DefaultKey, "Default Ship Via", "string (policy ID)",
                "Default delivery-intent policy for sales orders.",
                ModuleSettingKind.Configuration, "Global / environment", ShipViaCatalog.DefaultId,
                "Choose an active policy with at least one eligible service.", "Settings → Ship Via")
        }).Concat(FedExOptions.Keys.Select(key => new ModuleSettingDefinition(key,
            key == FedExOptions.AccountNumberKey ? "FedEx sandbox account number" : key == FedExOptions.ApiKeyKey ? "FedEx sandbox API key" : "FedEx sandbox secret key",
            "string (secret)", "Staged sandbox setup only; no rates, labels or API calls.",
            ModuleSettingKind.Configuration, "Global / environment", "Not set",
            "No spaces or controls; account number up to 50 characters, API credentials up to 4096. Blank preserves; explicit clear masks inheritance.",
            "Settings → FedEx sandbox setup") { Sensitive = true })).ToArray();
}
