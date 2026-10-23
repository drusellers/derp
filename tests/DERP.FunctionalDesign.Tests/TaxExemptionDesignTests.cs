using DERP.Tax;

namespace DERP.FunctionalDesign.Tests;

public sealed class TaxExemptionDesignTests
{
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void Exemptions_map_only_existing_customers_and_preserve_original_sales_definition(bool exists, bool canApply)
    {
        var definition = DesignCatalog.Get("simulated-tax-exemptions", 1);
        var id = Guid.NewGuid();
        var session = new DesignSession(Guid.NewGuid(), "Exemptions", definition, "Development");
        session.ReplaceAnswers([DesignDocumentTests.Answer("exemptions", new[] { new StubTaxExemption(id, "Resale test") })]);
        var facts = new DesignFacts("test", [], exists ? [new("customer", "C-01", id, Guid.NewGuid(), true)] : [], []);
        var plan = DesignBindings.Plan(session, definition, facts, DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.EqualTo(canApply));
        if (canApply) Assert.That(plan.Changes.Single().Key, Is.EqualTo(StubTaxOptions.ExemptionsKey));
        Assert.That(DesignBindings.ConfigurationKeysFor(definition), Is.EqualTo(new[] { StubTaxOptions.ExemptionsKey }));
        Assert.That(DesignCatalog.Get("sales-tax-and-posting", 1).Questions.Count, Is.EqualTo(13));
    }

    [TestCase("[]", true)]
    [TestCase("[null]", false)]
    [TestCase("[{}]", false)]
    [TestCase("{}", false)]
    public void Explicit_empty_list_clears_but_malformed_exemptions_block(string json, bool canApply)
    {
        var definition = DesignCatalog.Get("simulated-tax-exemptions", 1);
        var session = new DesignSession(Guid.NewGuid(), "Exemptions", definition, "");
        session.ReplaceAnswers([new("exemptions", System.Text.Json.JsonSerializer.SerializeToElement(System.Text.Json.JsonSerializer.Deserialize<object>(json)))]);
        var plan = DesignBindings.Plan(session, definition, new("test", [], [], []), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.EqualTo(canApply));
        if (canApply) Assert.That(plan.Changes.Single().Value, Is.EqualTo("[]"));
    }
}
