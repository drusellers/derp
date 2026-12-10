using System.Net;
using System.Text.Json;
using DERP.Configuration;
using DERP.Customers;
using DERP.Migrations;
using DERP.OrderToCash;
using DERP.Tax;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string TaxPath = "/settings/tax";
    private static Dictionary<string, string> TaxForm(string html) => new()
    {
        ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
        ["Input.Rates[0].Jurisdiction"] = "State", ["Input.Rates[0].TaxType"] = "sales", ["Input.Rates[0].Percent"] = "5",
        ["Input.Rates[1].Jurisdiction"] = "County", ["Input.Rates[1].TaxType"] = "sales", ["Input.Rates[1].Percent"] = "1.25",
        ["Input.Rates[2].Jurisdiction"] = "City", ["Input.Rates[2].TaxType"] = "sales", ["Input.Rates[2].Percent"] = "0.5",
        ["Input.ShippingTaxable"] = "true", ["Input.Subtotal"] = "100", ["Input.Shipping"] = "10"
    };

    [Test]
    public async Task Tax_settings_preview_is_read_only_and_save_is_scoped_audited_atomic_and_stale_protected()
    {
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new(StubTaxOptions.RatesKey, "[]", "Development", "application/json", "Keep tax description"),
            new("Unrelated:TaxTest", "keep", "Development")]);
        var html = await Get(TaxPath);
        Assert.That(html, Does.Contain("Tax settings").And.Contain("Currently loaded value").And.Contain("Development"));
        Assert.That(html, Does.Contain("class=\"editor\" aria-labelledby=\"rates-title\"")
            .And.Contain("class=\"editor\" aria-labelledby=\"exemptions-title\""));
        Assert.That(await Get("/settings"), Does.Contain("href=\"/settings/tax\""));
        using (var noCsrf = await client.PostAsync(TaxPath, new FormUrlEncodedContent(TaxForm(html))))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var before = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync();
        using (var preview = await Post(TaxPath + "?handler=Preview", TaxForm(html)))
        {
            var body = await preview.Content.ReadAsStringAsync();
            Assert.That(body, Does.Contain("Example tax: 7.43").And.Contain("County").And.Contain("City"));
        }
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").OrderBy(e => e.Key).Select(e => e.Version).ToArrayAsync(), Is.EqualTo(before));
        using (var saved = await Post(TaxPath, TaxForm(html))) await AssertRedirect(saved);
        var row = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Key == StubTaxOptions.RatesKey && e.EnvironmentName == "Development");
        Assert.That(StubTaxOptions.Parse<StubTaxRate>(row.Value).Select(r => r.Rate), Is.EqualTo(new[] { .05m, .0125m, .005m }));
        Assert.That(row.Description, Is.EqualTo("Keep tax description"));
        Assert.That(row.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key == "Unrelated:TaxTest" && e.EnvironmentName == "Development").Select(e => e.Value).SingleAsync(), Is.EqualTo("keep"));
        using var stale = await Post(TaxPath, TaxForm(html));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [TestCase("-1")]
    [TestCase("101")]
    [TestCase("0.0000001")]
    [TestCase("garbage")]
    public async Task Tax_settings_reject_invalid_percent_without_writing(string percent)
    {
        await using var db = EmailConfiguration();
        var html = await Get(TaxPath);
        var form = TaxForm(html); form["Input.Rates[0].Percent"] = percent;
        var before = await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Tax:")).OrderBy(e => e.Id).Select(e => e.Version).ToArrayAsync();
        using var response = await Post(TaxPath, form);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("validation-summary-errors"));
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key.StartsWith("Tax:")).OrderBy(e => e.Id).Select(e => e.Version).ToArrayAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task Tax_settings_customer_exemption_preview_and_removal_preserve_explicit_reasons()
    {
        await using var customers = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var customer = new Customer("Tax exempt " + Guid.NewGuid().ToString("N"));
        customers.Add(customer); await customers.SaveChangesAsync();
        using (var savedRates = await Post(TaxPath, TaxForm(await Get(TaxPath)))) await AssertRedirect(savedRates);
        var form = new Dictionary<string, string>
        {
            ["Exemptions.ExpectedVersion"] = Hidden(await Get(TaxPath), "Exemptions.ExpectedVersion"),
        };
        form["Exemptions.Rows[0].CustomerId"] = customer.Id.ToString();
        form["Exemptions.Rows[0].Reason"] = "Resale simulation";
        form["Exemptions.PreviewCustomerId"] = customer.Id.ToString();
        using (var preview = await Post(TaxPath + "?handler=PreviewExemptions", form))
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("Example tax: 0.00").And.Contain("Resale simulation"));
        using (var saved = await Post(TaxPath + "?handler=Exemptions", form)) await AssertRedirect(saved);
        await using var db = EmailConfiguration();
        var exemptions = await db.ConfigurationEntries.AsNoTracking().SingleAsync(e => e.Key == StubTaxOptions.ExemptionsKey && e.EnvironmentName == "Development");
        Assert.That(StubTaxOptions.Parse<StubTaxExemption>(exemptions.Value).Single(), Is.EqualTo(new StubTaxExemption(customer.Id, "Resale simulation")));
        form["Exemptions.ExpectedVersion"] = Hidden(await Get(TaxPath), "Exemptions.ExpectedVersion");
        form["Exemptions.Rows[0].Remove"] = "true";
        using (var saved = await Post(TaxPath + "?handler=Exemptions", form)) await AssertRedirect(saved);
        Assert.That(await db.ConfigurationEntries.AsNoTracking().Where(e => e.Key == StubTaxOptions.ExemptionsKey && e.EnvironmentName == "Development").Select(e => e.Value).SingleAsync(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task Tax_editors_have_separate_forms_validation_and_concurrency()
    {
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetManyAsync([
            new(StubTaxOptions.RatesKey, "[]", "Development"),
            new(StubTaxOptions.ShippingKey, "true", "Development"),
            new(StubTaxOptions.ExemptionsKey, "[]", "Development")]);
        var customerPath = await Master("customers", "SPLIT-TAX-" + Guid.NewGuid().ToString("N")[..8], "Split tax customer");
        var customerId = Guid.Parse(System.Text.RegularExpressions.Regex.Match(customerPath, @"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var html = await Get(TaxPath);
        var forms = System.Text.RegularExpressions.Regex.Matches(html, "<form\\b[^>]*>[\\s\\S]*?</form>")
            .Select(m => m.Value).ToArray();
        var rateForm = forms.Single(f => f.Contains("Save rate components"));
        var exemptionForm = forms.Single(f => f.Contains("Save customer exemptions"));
        Assert.That(rateForm, Does.Contain("Input.ExpectedVersion").And.Not.Contain("Exemptions.Rows"));
        Assert.That(exemptionForm, Does.Contain("Exemptions.ExpectedVersion").And.Not.Contain("Input.Rates"));
        Assert.That(rateForm, Does.Contain("__RequestVerificationToken"));
        Assert.That(exemptionForm, Does.Contain("__RequestVerificationToken"));
        var rates = TaxForm(html);
        rates["Exemptions.Rows[0].CustomerId"] = "malformed-unrelated-customer";
        using (var saved = await Post(TaxPath, rates)) await AssertRedirect(saved);
        var rateVersion = await db.ConfigurationEntries.AsNoTracking()
            .Where(e => e.Key == StubTaxOptions.RatesKey && e.EnvironmentName == "Development").Select(e => e.Version).SingleAsync();
        var exemptions = new Dictionary<string, string>
        {
            // Token from before the rate edit remains valid for exemptions.
            ["Exemptions.ExpectedVersion"] = Hidden(html, "Exemptions.ExpectedVersion"),
            ["Exemptions.Rows[0].CustomerId"] = customerId.ToString(),
            ["Exemptions.Rows[0].Reason"] = "Resale",
            ["Input.Rates[0].Percent"] = "malformed-unrelated-rate",
        };
        using (var noCsrf = await client.PostAsync(TaxPath + "?handler=Exemptions", new FormUrlEncodedContent(exemptions)))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(TaxPath + "?handler=Exemptions", exemptions)) await AssertRedirect(saved);
        Assert.That(await db.ConfigurationEntries.AsNoTracking()
            .Where(e => e.Key == StubTaxOptions.RatesKey && e.EnvironmentName == "Development").Select(e => e.Version).SingleAsync(), Is.EqualTo(rateVersion));
        using (var staleRates = await Post(TaxPath, rates))
            Assert.That(staleRates.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using (var staleExemptions = await Post(TaxPath + "?handler=Exemptions", exemptions))
            Assert.That(staleExemptions.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        exemptions["Exemptions.ExpectedVersion"] = Hidden(await Get(TaxPath), "Exemptions.ExpectedVersion");
        exemptions["Exemptions.Rows[0].Reason"] = "";
        using (var invalid = await Post(TaxPath + "?handler=Exemptions", exemptions))
        {
            var body = await invalid.Content.ReadAsStringAsync();
            Assert.That(body, Does.Contain("single-line reason").And.Contain(customerId.ToString()));
            var section = body[body.IndexOf("<section id=\"exemptions\"", StringComparison.Ordinal)..];
            Assert.That(section, Does.Contain("validation-summary-errors"));
        }
        var savedExemptions = await db.ConfigurationEntries.AsNoTracking()
            .Where(e => e.Key == StubTaxOptions.ExemptionsKey && e.EnvironmentName == "Development").Select(e => e.Value).SingleAsync();
        Assert.That(StubTaxOptions.Parse<StubTaxExemption>(savedExemptions).Single().Reason, Is.EqualTo("Resale"));
    }

    [Test]
    public async Task Tax_section_saves_preserve_unrelated_inheritance_and_do_not_validate_the_other_section()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = "Split-" + Guid.NewGuid().ToString("N");
        var settings = new TaxSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetAsync(new(StubTaxOptions.ExemptionsKey, "invalid JSON", scope));
        var first = await settings.Read(scope);
        await settings.SaveRates(scope, new(first.RatesVersion, [new("State", "sales", .05m)], true));
        Assert.That((await settings.Read(scope)).Values[StubTaxOptions.ExemptionsKey].Value, Is.EqualTo("invalid JSON"));
        await store.SetAsync(new(StubTaxOptions.RatesKey, "invalid JSON", scope));
        var before = await settings.Read(scope);
        await settings.SaveExemptions(scope, new(before.ExemptionsVersion, []));
        var after = await settings.Read(scope);
        Assert.That(after.Values[StubTaxOptions.RatesKey].Value, Is.EqualTo("invalid JSON"));
        Assert.That(after.RatesVersion, Is.EqualTo(before.RatesVersion));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.SaveExemptions(scope, new(before.ExemptionsVersion, [])));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new TaxSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("WriteConfiguration"))
            .SaveExemptions(scope, new(after.ExemptionsVersion, [])));

        var inheritedScope = "Inherited-" + Guid.NewGuid().ToString("N");
        var inherited = await settings.Read(inheritedScope);
        await settings.SaveRates(inheritedScope, new(inherited.RatesVersion, [], false));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == inheritedScope && e.Key == StubTaxOptions.ExemptionsKey), Is.Zero);
        var changed = await settings.Read(inheritedScope);
        await store.SetAsync(new(StubTaxOptions.RatesKey, "[]"));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.SaveRates(inheritedScope, new(changed.RatesVersion, [], true)));
    }

    [Test]
    public async Task Tax_settings_authorization_inherited_changes_unknown_customers_and_noop_saves()
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        var scope = "Tax-" + Guid.NewGuid().ToString("N");
        var settings = new TaxSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetAsync(new(StubTaxOptions.RatesKey, "[]"));
        var first = await settings.Read(scope);
        var request = new SaveTaxSettings(first.Version, [new("State", "sales", .05m)], false, []);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new TaxSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new TaxSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess("WriteConfiguration")).Save(scope, request));
        Assert.ThrowsAsync<ArgumentException>(() => settings.Save(scope, request with { Exemptions = [new(Guid.NewGuid(), "Unknown")] }));
        Assert.That(await db.ConfigurationEntries.CountAsync(e => e.EnvironmentName == scope), Is.Zero);
        await store.SetAsync(new(StubTaxOptions.RatesKey, JsonSerializer.Serialize(new[] { new StubTaxRate("Global", "sales", .01m) })));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => settings.Save(scope, request));
        await settings.Save(scope, request with { ExpectedVersion = (await settings.Read(scope)).Version });
        var saved = await settings.Read(scope);
        await settings.Save(scope, request with { ExpectedVersion = saved.Version });
        Assert.That((await settings.Read(scope)).Version, Is.EqualTo(saved.Version));
    }
}

public sealed class StubTaxSettingsTests
{
    [Test]
    public async Task Stub_components_are_additive_shipping_can_be_untaxed_and_exemption_evidence_is_customer_specific()
    {
        var id = Guid.NewGuid();
        var rates = new StubTaxRate[] { new("State", "sales", .05m), new("County", "sales", .0125m), new("City", "sales", .005m) };
        var request = new TaxRequest(Guid.NewGuid(), Guid.NewGuid(), id, new(2026, 1, 1), "USD", new("Test", "", null, "", "", "", ""), null,
            [new("goods", 1, 100, 100), new("shipping", 1, 10, 10, true)]);
        var provider = new StubTaxProvider(rates, false, [new(id, "Resale test")]);
        var exempt = await provider.Calculate(request);
        Assert.That(exempt.Components.All(c => c.TaxableAmount == 0 && c.Amount == 0), Is.True);
        Assert.That(exempt.EvidenceJson, Does.Contain("Resale test").And.Contain(id.ToString()));
        var ordinary = await provider.Calculate(request with { CustomerId = Guid.NewGuid() });
        Assert.That(ordinary.Components.Sum(c => c.Amount), Is.EqualTo(6.75m));
        Assert.That(ordinary.Components.Where(c => c.LineReference == "shipping").All(c => c.TaxableAmount == 0), Is.True);
        Assert.That((await new StubTaxProvider(rates).Calculate(request)).Components.Sum(c => c.Amount), Is.EqualTo(7.43m));
        Assert.That((await StubTaxProvider.FromJson(null).Calculate(request)).Components.Sum(c => c.Amount), Is.Zero);
    }

    [Test]
    public void Invalid_and_duplicate_settings_never_become_silent_zero_tax()
    {
        Assert.Throws<ArgumentException>(() => StubTaxOptions.Parse<StubTaxRate>("[{\"jurisdiction\":\"State\",\"taxType\":\"sales\"}]"));
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateRates([new("State", "sales", .05m), new("State", "sales", .02m)]));
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateExemptions([new(Guid.Empty, "test")]));
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateExemptions([new(id, "test"), new(id, "duplicate")]));
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateExemptions([new(id, "")]));
    }
}
