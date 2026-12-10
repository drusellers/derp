using DERP.Web.Pages.Settings;
using DERP.Web.Widgets.Customers;
using DERP.OrderToCash;

namespace DERP.Web.UserInterfaceManagement;

public static class PilotUiTargets
{
    public static string PostingField(string role) => role switch
    {
        "Receivables" => "receivables-account", "Revenue" => "revenue-account", "Cash" => "cash-account",
        "ShippingRevenue" => "shipping-revenue-account", "TaxPayable" => "tax-payable-account",
        _ => throw new ArgumentException("Unknown sales posting role.")
    };
    public static IServiceCollection AddPilotUiTargets(this IServiceCollection services)
    {
        foreach (var role in SalesPostingPolicy.Roles)
        {
            var key = PostingField(role.Key.Split(':').Last());
            services.AddSingleton(new UiFieldDefinition(key, "screen", SettingsScreens.SalesPosting, role.Label,
                $"Active {role.Type} account number, not a UUID. Select an account or create it atomically when saving.", "account-number", true, role.Required, ["ReadConfiguration", "WriteConfiguration"], "Select-existing mode; create mode uses the new account fields."));
            services.AddSingleton(new UiFieldDefinition(key + "-mode", "screen", SettingsScreens.SalesPosting, role.Label + " entry mode",
                "Select an existing account or create a new account during save.", "select-or-create", true, true, ["ReadConfiguration", "WriteConfiguration"]));
            foreach (var part in new[] { "number", "name" })
                services.AddSingleton(new UiFieldDefinition(key + "-new-" + part, "screen", SettingsScreens.SalesPosting, "New " + role.Label + " " + part,
                    "Used only in create mode; account creation and mapping commit together.", "text", true, true,
                    ["ReadConfiguration", "WriteConfiguration", "CreateAccount"], "Create-new mode only.") { RequiresResourceContext = true });
        }
        services.AddSingleton(new UiActionDefinition("settings.sales-posting.save", "screen", SettingsScreens.SalesPosting, "Save posting accounts",
            "Save environment-scoped mappings with a fresh ExpectedVersion. Host overrides and reload timing still apply.", UiActionKind.BusinessOperation,
            ["ReadConfiguration", "WriteConfiguration"], typeof(SaveSalesPostingSettings), "SalesPostingSettingsOperations.Save / Settings/SalesPosting.OnPost",
            "Audited atomic settings/account creation; CreateAccount is checked for each new account. No accounting posting."));
        foreach (var (key, label) in new[] { ("number", "Number"), ("status", "Status"), ("primary-contact", "Primary contact"), ("email", "Email"), ("phone", "Phone") })
            services.AddSingleton(new UiFieldDefinition(key, "widget", "sales.customer-details", label, "Read-only customer " + label.ToLowerInvariant() + ".", "text", false, false, ["ReadCustomer"], key is "number" or "status" ? null : "ShowContactDetails configuration."));
        foreach (var (key, label) in new[] { ("payment-term", "Default payment term"), ("payment-timing", "Payment timing"), ("credit-limit", "Credit limit") })
            services.AddSingleton(new UiFieldDefinition(key, "widget", "receivables.customer-terms", label, "Read-only " + label.ToLowerInvariant() + "; editing is in the existing customer editor.", key == "credit-limit" ? "decimal" : "text", false, false,
                ["ReadCustomerFinancialSettings"], key == "credit-limit" ? "ShowCreditLimit configuration." : null));
        services.AddSingleton(new UiActionDefinition("edit-customer", "screen", CustomerScreens.Detail, "Edit customer", "Navigate to the existing customer editor; editor authorization still applies.", UiActionKind.Navigation, ["ReadCustomer"]));
        services.AddSingleton(new UiActionDefinition("open-terms", "widget", "receivables.customer-terms", "Open terms and credit", "Navigate to the existing customer editor terms section; not an inline form.", UiActionKind.Navigation, ["ReadCustomerFinancialSettings"]));
        return services;
    }
}
