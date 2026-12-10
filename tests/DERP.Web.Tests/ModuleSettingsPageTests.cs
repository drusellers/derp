using System.Text.Json;

namespace DERP.Web.Tests;

public sealed class ModuleSettingsPageTests
{
    [TestCase("payables", "VendorFinancialSettings.CreditLimit", "Supplier credit limit", "decimal (money)")]
    [TestCase("receivables", "CustomerFinancialSettings.DefaultTermId", "Default payment term", "UUID (payment term)")]
    [TestCase("email", "Email:Provider", "Delivery provider", "string (provider)")]
    [TestCase("tax", "Tax:Stub:ShippingTaxable", "Tax shipping", "boolean")]
    [TestCase("sales-operations", "Sales:Accounts:Receivables", "Accounts receivable", "string (GL account number)")]
    [TestCase("purchasing-operations", "Purchasing:Accounts:FreightExpense", "Inbound freight expense", "string (GL account number)")]
    [TestCase("warehouse-execution", "WarehouseFacility.RequirePicking", "Require picking", "boolean")]
    [TestCase("general-ledger", "AccountingPeriod.Status", "Posting period status", "AccountingPeriodStatus")]
    [TestCase("payment-terms", "PaymentTerm.Days", "Net days", "integer")]
    [TestCase("llm", "Llm:Providers:openai:ApiKey", "openai API key", "string (secret)")]
    [TestCase("processes", "Processes:Enabled", "Guided processes enabled", "boolean")]
    [TestCase("event-management", "Events:Worker:Concurrency", "Concurrent deliveries", "integer")]
    [TestCase("edi-integration", "PartnerAgreement.UsageIndicator", "Usage indicator", "string (X12 usage)")]
    public async Task Settings_tab_shows_owner_definitions_without_other_section_content(string module, string key, string name, string type)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync($"/documentation/modules/{module}/settings?includeHosts=true");
        Assert.That(html, Does.Contain("<h2>Settings</h2>").And.Contain($"data-setting-definition=\"{key}\"")
            .And.Contain(name).And.Contain(type).And.Contain("Default / fallback").And.Contain("Rules:")
            .And.Contain("Maintain via").And.Contain("not current database or runtime values")
            .And.Not.Contain("Used by").And.Not.Contain("Contributed screens").And.Not.Contain("<h5>Public operations"));
        Assert.That(html, Does.Contain($"aria-current=\"page\" href=\"/documentation/modules/{module}/settings?includeHosts=true\""));
    }

    [Test]
    public async Task Empty_inventories_are_explicit_and_settings_stay_out_of_operations()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        foreach (var module in new[] { "inventory", "host" })
        {
            var html = await client.GetStringAsync($"/documentation/modules/{module}/settings");
            Assert.That(html, Does.Contain("No settings declared for this module."));
        }
        var operations = await client.GetStringAsync("/documentation/modules/payables/operations");
        Assert.That(operations, Does.Not.Contain("data-setting-definition=").And.Not.Contain("owned business resources"));
    }

    [Test]
    public async Task Documentation_and_module_api_export_only_static_metadata_never_configured_credentials()
    {
        const string secret = "settings-page-secret-must-not-appear";
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["Llm:Providers:openai:ApiKey"] = secret,
            ["Email:Directory"] = "/private/current-runtime-value"
        });
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/modules/llm/settings");
        Assert.That(html, Does.Contain("Secret · values never shown").And.Not.Contain(secret));
        var email = await client.GetStringAsync("/documentation/modules/email/settings");
        Assert.That(email, Does.Not.Contain("/private/current-runtime-value"));
        var json = await client.GetStringAsync("/api/modules/llm");
        Assert.That(json, Does.Not.Contain(secret));
        using var document = JsonDocument.Parse(json);
        var metadata = document.RootElement.GetProperty("data").GetProperty("settings").EnumerateArray()
            .Single(setting => setting.GetProperty("key").GetString() == "Llm:Providers:openai:ApiKey");
        Assert.That(metadata.GetProperty("sensitive").GetBoolean(), Is.True);
        Assert.That(metadata.GetProperty("default").GetString(), Is.EqualTo("Not set"));
    }
}
