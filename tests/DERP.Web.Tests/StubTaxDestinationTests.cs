using DERP.Tax;

namespace DERP.Web.Tests;

public sealed class StubTaxDestinationTests
{
    private static TaxRequest Request(string country = "US", string region = "TX") => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        new(2026, 1, 1), "USD", new("Demo", "", null, "", region, "", country), null,
        [new("goods", 1, 100, 100), new("freight", 1, 10, 10, true)]);

    [TestCase("TX")]
    [TestCase("PR")]
    [TestCase("AE")]
    public async Task Only_the_matched_destination_is_charged_and_evidenced(string region)
    {
        var rates = new[] { "TX", "PR", "AE" }.Select(r => new StubTaxRate("US-" + r, "sales", .03m, "US", r)).ToArray();
        var result = await new StubTaxProvider(rates).Calculate(Request("us", region.ToLowerInvariant()));
        Assert.That(result.ProviderVersion, Is.EqualTo("3"));
        Assert.That(result.Components.Count, Is.EqualTo(2));
        Assert.That(result.Components.All(c => c.Jurisdiction == "US-" + region), Is.True);
        Assert.That(result.Components.Sum(c => c.Amount), Is.EqualTo(3.30m));
        Assert.That(result.EvidenceJson, Does.Contain("Destination").And.Contain("Simulated"));
    }

    [Test]
    public async Task Legacy_global_components_still_add_and_customer_exemptions_zero_the_matched_basis()
    {
        var request = Request();
        StubTaxRate[] rates = [new("US-TX", "sales", .03m, "US", "TX"), new("Demo local", "sales", .01m)];
        var normal = await new StubTaxProvider(rates, false).Calculate(request);
        Assert.That(normal.Components.Sum(c => c.Amount), Is.EqualTo(4m));
        var exempt = await new StubTaxProvider(rates, true, [new(request.CustomerId, "Demo exemption")]).Calculate(request);
        Assert.That(exempt.Components.All(c => c.Amount == 0 && c.TaxableAmount == 0), Is.True);
        Assert.That(exempt.EvidenceJson, Does.Contain("Demo exemption").And.Contain("US-TX"));
        Assert.That((await new StubTaxProvider(rates, true, [new(Guid.NewGuid(), "Someone else")]).Calculate(request))
            .Components.Sum(c => c.Amount), Is.EqualTo(4.40m));
    }

    [TestCase("US", "ZZ")]
    [TestCase("CA", "TX")]
    [TestCase("", "")]
    public void Unmatched_destinations_fail_instead_of_silently_returning_zero(string country, string region) =>
        Assert.ThrowsAsync<TaxProviderException>(async () => await new StubTaxProvider([new("US-TX", "sales", .03m, "US", "TX")])
            .Calculate(Request(country, region)));

    [TestCase("US", null)]
    [TestCase(null, "TX")]
    [TestCase("us", "TX")]
    [TestCase("USA", "TX")]
    [TestCase("US", "Texas")]
    public void Invalid_or_half_scoped_rates_are_rejected(string? country, string? region) =>
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateRates([new("Demo", "sales", .03m, country, region)]));

    [Test]
    public void Global_and_scoped_rows_cannot_produce_duplicate_component_keys() =>
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateRates([
            new("State", "sales", .03m), new("State", "sales", .04m, "US", "TX")]));

    [Test]
    public void Duplicate_destination_components_are_rejected() =>
        Assert.Throws<ArgumentException>(() => StubTaxOptions.ValidateRates([
            new("US-TX", "sales", .03m, "US", "TX"), new("US-TX", "sales", .04m, "US", "TX")]));
}
