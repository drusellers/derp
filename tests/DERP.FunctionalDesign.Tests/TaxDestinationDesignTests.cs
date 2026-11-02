using DERP.Tax;

namespace DERP.FunctionalDesign.Tests;

public sealed class TaxDestinationDesignTests
{
    [Test]
    public void Supplemental_destination_interview_plans_only_rates_and_shipping_without_company_prerequisites()
    {
        var definition = DesignCatalog.Get("simulated-tax-destinations", 1);
        Assert.That(DesignDocuments.ReadDefinition(definition.Markdown).Hash, Is.EqualTo(definition.Hash));
        var session = new DesignSession(Guid.NewGuid(), "US demo tax", definition, "");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("stub-rates", new[] { new StubTaxRate("US-TX", "sales", .03m, "US", "TX") }),
            DesignDocumentTests.Answer("shipping-taxable", true)]);
        var plan = DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(new[] { StubTaxOptions.RatesKey, StubTaxOptions.ShippingKey }));
        Assert.That(plan.Changes.Single(c => c.Key == StubTaxOptions.RatesKey).Value, Does.Contain("countryCode").And.Contain("TX"));
        Assert.That(DesignBindings.ConfigurationKeysFor(definition), Does.Not.Contain(StubTaxOptions.ExemptionsKey));
        Assert.That(DesignCatalog.Get("sales-tax-and-posting", 1).Questions.Count, Is.EqualTo(13));
        Assert.That(DesignCatalog.Get("sales-tax-and-posting", 2).Questions.Count, Is.EqualTo(14));
    }
}
