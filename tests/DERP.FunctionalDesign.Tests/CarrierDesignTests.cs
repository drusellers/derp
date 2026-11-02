using DERP.OrderToCash;

namespace DERP.FunctionalDesign.Tests;

public sealed class CarrierDesignTests
{
    [Test]
    public void Carrier_catalog_and_default_are_reviewed_together_without_inventing_origin_or_accounts()
    {
        var definition = DesignCatalog.Get("freight-carriers", 1);
        Assert.That(DesignDocuments.ReadDefinition(definition.Markdown).Hash, Is.EqualTo(definition.Hash));
        var session = new DesignSession(Guid.NewGuid(), "Demo carriers", definition, "Development");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("freight-catalog", FreightCatalog.Defaults),
            DesignDocumentTests.Answer("freight-catalog-default", "first-class")]);
        var plan = DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(new[] { FreightCatalog.Key, FreightOptions.ServiceKey }));
        Assert.That(plan.Changes.Single(c => c.Key == FreightCatalog.Key).Value, Does.Contain("first-class").And.Contain("calendarDays\":null"));
        var exported = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(exported.Answers.Count, Is.EqualTo(2));
        Assert.That(DesignCatalog.Get("simulated-freight", 1).Header.Version, Is.EqualTo(1));
    }

    [Test]
    public void Inactive_defaults_and_invalid_catalogs_block_application()
    {
        var definition = DesignCatalog.Get("freight-carriers", 1);
        var session = new DesignSession(Guid.NewGuid(), "Bad carrier", definition, "");
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("freight-catalog", FreightCatalog.Defaults),
            DesignDocumentTests.Answer("freight-catalog-default", "not-installed")]);
        Assert.That(DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers([
            DesignDocumentTests.Answer("freight-catalog", Array.Empty<FreightCarrier>()),
            DesignDocumentTests.Answer("freight-catalog-default", "three-day")]);
        Assert.That(DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow).CanApply, Is.False);
    }
}
