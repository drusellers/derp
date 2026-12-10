using DERP.Abstractions.Modules;
using DERP.ApplicationComposition;
using DERP.ModuleManagement;

namespace DERP.ModuleManagement.Tests;

public sealed class ModuleSettingsTests
{
    [Test]
    public void Owners_declare_setting_keys_using_their_existing_options_and_policies()
    {
        var registry = DerpModules.CreateRegistry();
        Assert.That(Keys("email"), Is.EquivalentTo(DERP.Email.EmailSettingsOperations.SettingKeys));
        Assert.That(Keys("tax"), Is.EquivalentTo(new[] { DERP.Tax.StubTaxOptions.RatesKey, DERP.Tax.StubTaxOptions.ShippingKey, DERP.Tax.StubTaxOptions.ExemptionsKey }));
        Assert.That(Keys("purchasing-operations"), Is.EquivalentTo(DERP.ProcureToPay.PurchasePostingPolicy.Roles.Select(r => r.Key)
            .Concat(DERP.ProcureToPay.PurchaseInvoiceChargesPolicy.Roles.Select(r => r.Key))));
        Assert.That(Keys("sales-operations"), Is.EquivalentTo(DERP.OrderToCash.SalesPostingPolicy.Roles.Select(r => r.Key)
            .Concat(DERP.OrderToCash.FreightOptions.Keys).Concat(DERP.OrderToCash.FedExOptions.Keys)));
        Assert.That(DERP.Llm.LlmOptions.Keys.Except(Keys("llm")), Is.Empty);
        Assert.That(registry.Get("payables").Settings.All(s => s.Kind == ModuleSettingKind.Record && s.Scope == "Per vendor"), Is.True);
        Assert.That(Keys("payables"), Does.Contain("VendorFinancialSettings.DefaultTermId").And.Contain("VendorFinancialSettings.CreditLimit"));
        Assert.That(registry.Get("inventory").Settings, Is.Empty);
        var secrets = registry.All.SelectMany(m => m.Settings).Where(s => s.Sensitive).ToArray();
        Assert.That(secrets, Has.Length.EqualTo(7));
        Assert.That(registry.Get("email").Settings.Single(s => s.Key == "Email:Smtp:Password").Sensitive, Is.True);
        Assert.That(registry.Get("sales-operations").Settings.Where(s => DERP.OrderToCash.FedExOptions.Keys.Contains(s.Key)).All(s => s.Sensitive), Is.True);
        Assert.That(secrets.All(s => s.Default == "Not set"), Is.True);
        IEnumerable<string> Keys(string module) => registry.Get(module).Settings.Select(s => s.Key);
    }

    [Test]
    public void Registry_copies_setting_lists_and_allows_same_field_name_for_different_owners()
    {
        var settings = new List<ModuleSettingDefinition> { Setting() };
        var registry = new ModuleRegistry([new TestModule(Definition() with { Settings = settings }),
            new TestModule(new("b", "DERP.B", "B", "B module", "platform") { Settings = settings })]);
        settings.Clear();
        Assert.That(registry.Get("a").Settings.Single().Key, Is.EqualTo("Feature:Enabled"));
        Assert.That(registry.Get("b").Settings.Single().Key, Is.EqualTo("Feature:Enabled"));
        Assert.Throws<NotSupportedException>(() => ((IList<ModuleSettingDefinition>)registry.Get("a").Settings).Clear());
    }

    [Test]
    public void Registry_rejects_duplicate_incomplete_invalid_or_secret_default_metadata()
    {
        var setting = Setting();
        Assert.Throws<ArgumentException>(() => Register([setting, setting]));
        foreach (var invalid in new[] { setting with { Key = "" }, setting with { Name = "" }, setting with { Type = "" },
            setting with { Description = "" }, setting with { Scope = "" }, setting with { Default = "" },
            setting with { Constraints = "" }, setting with { Maintenance = "" },
            setting with { Kind = (ModuleSettingKind)100 }, setting with { Sensitive = true, Default = "credential" } })
            Assert.Throws<ArgumentException>(() => Register([invalid]));
    }

    private static ModuleDefinition Definition() => new("a", "DERP.A", "A", "A module", "platform");
    private static ModuleSettingDefinition Setting() => new("Feature:Enabled", "Enabled", "boolean", "Enable presentation",
        ModuleSettingKind.Configuration, "Global / environment", "false", "true or false", "Deployment configuration");
    private static ModuleRegistry Register(IReadOnlyList<ModuleSettingDefinition> settings) =>
        new([new TestModule(Definition() with { Settings = settings })]);
    private sealed record TestModule(ModuleDefinition Definition) : IModule;
}
