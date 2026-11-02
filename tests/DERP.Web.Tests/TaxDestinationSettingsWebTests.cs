using System.Net;
using System.Text.Json;
using DERP.Tax;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Tax_settings_round_trip_destination_selectors_and_preview_the_selected_region()
    {
        var html = await Get(TaxPath);
        var form = new Dictionary<string, string>
        {
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.Rates[0].Jurisdiction"] = "US-TX", ["Input.Rates[0].TaxType"] = "sales",
            ["Input.Rates[0].Percent"] = "3", ["Input.Rates[0].CountryCode"] = "US", ["Input.Rates[0].Region"] = "TX",
            ["Input.Rates[1].Jurisdiction"] = "US-PR", ["Input.Rates[1].TaxType"] = "sales",
            ["Input.Rates[1].Percent"] = "3", ["Input.Rates[1].CountryCode"] = "US", ["Input.Rates[1].Region"] = "PR",
            ["Input.ShippingTaxable"] = "true", ["Input.Subtotal"] = "100", ["Input.Shipping"] = "10",
            ["Input.CountryCode"] = "US", ["Input.Region"] = "PR"
        };
        using (var preview = await Post(TaxPath + "?handler=Preview", form))
        {
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("Example tax: 3.30"));
        }
        using (var saved = await Post(TaxPath, form)) await AssertRedirect(saved);
        html = await Get(TaxPath);
        Assert.That(html, Does.Contain("name=\"Input.Rates[0].Region\"").And.Contain("value=\"TX\"").And.Contain("value=\"PR\""));
        await using var source = Npgsql.NpgsqlDataSource.Create(connectionString);
        var settings = new DERP.OrderToCash.TaxSettingsOperations(source, TimeProvider.System, new SettingsActor(), new AllowTaxSettings());
        var snapshot = await settings.Read("Development");
        var rates = StubTaxOptions.Parse<StubTaxRate>(snapshot.Values[StubTaxOptions.RatesKey].Value);
        Assert.That(rates.Select(r => r.Region), Is.EqualTo(new[] { "TX", "PR" }));
        form["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion");
        form["Input.Region"] = "ZZ";
        using var unmatched = await Post(TaxPath + "?handler=Preview", form);
        Assert.That(unmatched.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await unmatched.Content.ReadAsStringAsync(), Does.Contain("No simulated rate is configured"));
    }

    private sealed record SettingsActor : DERP.Abstractions.ICurrentActor { public string ActorId => "destination-settings-test"; }
    private sealed class AllowTaxSettings : DERP.Abstractions.IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
