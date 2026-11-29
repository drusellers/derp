using DERP.GL;
using DERP.OrderToCash;

namespace DERP.FunctionalDesign.Tests;

public sealed class FreightDesignTests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("simulated-freight", 1);
    private static DesignSession Interview(string provider = "simulated")
    {
        var session = new DesignSession(Guid.NewGuid(), "Freight", Definition, "Development");
        session.ReplaceAnswers(new[] {
            DesignDocumentTests.Answer("freight-provider", provider),
            DesignDocuments.Normalize(Definition, DesignDocumentTests.Answer("freight-origin", " main ")),
            DesignDocumentTests.Answer("freight-service", "three-day"),
            DesignDocumentTests.Answer("ship-to-customer", "C1"),
            DesignDocumentTests.Answer("shipping-revenue-account", "4100")
        });
        return session;
    }
    private static DesignFacts Facts(bool addressed = true, bool active = true) => new("test", [], [
        new("warehouse", "MAIN", Guid.NewGuid(), Guid.NewGuid(), active, AddressComplete: addressed),
        new("customer", "C1", Guid.Empty, Guid.NewGuid(), true),
        new("ship-to", "MAIN", Guid.NewGuid(), Guid.NewGuid(), true, CustomerId: Guid.Empty),
        new("gl-account", "4100", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Revenue)
    ], []);

    [Test]
    public void Freight_definition_round_trips_and_maps_only_supported_keys()
    {
        var session = Interview();
        var document = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(document.Answers, Has.Count.EqualTo(5));
        var plan = DesignBindings.Plan(session, Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(new[] {
            FreightOptions.OriginKey, FreightOptions.ServiceKey, "Sales:Accounts:ShippingRevenue" }));
        Assert.That(plan.Changes.Single(c => c.Key == FreightOptions.ServiceKey).Value, Is.EqualTo("three-day"));
    }
    [TestCase("fedex")]
    [TestCase("usps")]
    [TestCase("ups")]
    public void Future_carriers_block_without_activating_or_substituting_settings(string provider)
    {
        var plan = DesignBindings.Plan(Interview(provider), Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(plan.Items.Single(i => i.QuestionId == "freight-provider").State, Is.EqualTo("blocked"));
    }
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void Missing_address_or_inactive_origin_blocks_setup(bool addressed, bool active)
    {
        var plan = DesignBindings.Plan(Interview(), Definition, Facts(addressed, active), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Items.Single(i => i.QuestionId == "freight-origin").State, Is.EqualTo("blocked"));
        Assert.That(plan.Changes.Select(c => c.Key), Does.Not.Contain(FreightOptions.OriginKey));
    }
    [Test]
    public void Changed_warehouse_versions_invalidate_review_and_old_definitions_remain_unchanged()
    {
        var facts = Facts(); var session = Interview();
        var first = DesignBindings.Plan(session, Definition, facts, DateTimeOffset.UtcNow);
        var changed = facts with { References = facts.References.Select(r => r.Kind == "warehouse" ? r with { Version = Guid.NewGuid() } : r).ToArray() };
        Assert.That(DesignBindings.Plan(session, Definition, changed, DateTimeOffset.UtcNow).Fingerprint, Is.Not.EqualTo(first.Fingerprint));
        Assert.That(DesignCatalog.Get("sales-tax-and-posting", 1).Questions, Has.Count.EqualTo(13));
        Assert.That(DesignCatalog.Get("sales-tax-and-posting", 2).Questions, Has.Count.EqualTo(14));
    }
}
