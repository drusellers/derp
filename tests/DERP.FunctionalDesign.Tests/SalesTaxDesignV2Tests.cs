using DERP.GL;
using DERP.Tax;

namespace DERP.FunctionalDesign.Tests;

public sealed class SalesTaxDesignV2Tests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("sales-tax-and-posting", 2);

    private static DesignFacts Facts(Guid? customerId = null) => new("test", [],
        new[]
        {
            new DesignReference("gl-account", "1100", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Asset),
            new DesignReference("gl-account", "1000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Asset),
            new DesignReference("gl-account", "4000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Revenue),
            new DesignReference("gl-account", "2200", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Liability)
        }.Concat(customerId is { } id ? [new DesignReference("customer", "C-01", id, Guid.NewGuid(), false)] : []).ToArray(), []);

    private static DesignSession Interview(params DesignAnswer[] extra)
    {
        var session = new DesignSession(Guid.NewGuid(), "Sales tax v2", Definition, "Development");
        var answers = DesignDocumentTests.CompleteAnswers().ToDictionary(a => a.QuestionId);
        foreach (var answer in extra) answers[answer.QuestionId] = answer;
        session.ReplaceAnswers(answers.Values.ToArray());
        return session;
    }

    [Test]
    public void Catalog_preserves_v1_and_round_trips_v2_with_explicit_exemptions()
    {
        var original = DesignCatalog.Get("sales-tax-and-posting", 1);
        Assert.That(original.Questions.Count, Is.EqualTo(13));
        Assert.That(DesignBindings.ConfigurationKeysFor(original), Does.Not.Contain(StubTaxOptions.ExemptionsKey));
        Assert.That(Definition.Questions.Count, Is.EqualTo(14));
        Assert.That(Definition.Header.BindingVersion, Is.EqualTo(1));
        Assert.That(Definition.Questions.All(q => q.Markdown.Contains("Mapping notes:")), Is.True);
        Assert.That(DesignDocuments.ReadDefinition(Definition.Markdown).Hash, Is.EqualTo(Definition.Hash));
        Assert.That(DesignBindings.ConfigurationKeysFor(Definition), Does.Contain(StubTaxOptions.ExemptionsKey));
        var session = Interview(DesignDocumentTests.Answer("exemptions", Array.Empty<StubTaxExemption>()));
        var document = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(document.Header.DefinitionVersion, Is.EqualTo(2));
        Assert.That(document.Answers.Count, Is.EqualTo(14));
        var plan = DesignBindings.Plan(session, Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Single(c => c.Key == StubTaxOptions.ExemptionsKey).Value, Is.EqualTo("[]"));
        Assert.That(plan.Items.Select(i => i.QuestionId), Does.Contain("tax-calculation-refresh"));
    }

    [Test]
    public void Unanswered_is_not_an_explicit_empty_exemption_list()
    {
        var plan = DesignBindings.Plan(Interview(), Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Items.Single(i => i.QuestionId == "exemptions").State, Is.EqualTo("unanswered"));
        Assert.That(plan.Changes.Select(c => c.Key), Does.Not.Contain(StubTaxOptions.ExemptionsKey));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Exemptions_validate_existing_customers_in_the_combined_plan(bool exists)
    {
        var id = Guid.NewGuid();
        var session = Interview(DesignDocumentTests.Answer("exemptions", new[] { new StubTaxExemption(id, "Resale simulation") }));
        var plan = DesignBindings.Plan(session, Definition, Facts(exists ? id : null), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.EqualTo(exists));
        Assert.That(plan.Items.Single(i => i.QuestionId == "exemptions").State, Is.EqualTo(exists ? "ready" : "blocked"));
    }

    [TestCase("taxjar")]
    [TestCase("avalara")]
    public void Unsupported_providers_block_without_writing_retained_tax_answers(string provider)
    {
        var session = Interview(DesignDocumentTests.Answer("tax-provider", provider),
            DesignDocumentTests.Answer("exemptions", Array.Empty<StubTaxExemption>()));
        var plan = DesignBindings.Plan(session, Definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Items.Single(i => i.QuestionId == "exemptions").State, Is.EqualTo("inactive"));
        Assert.That(plan.Changes.Any(c => c.Key.StartsWith("Tax:", StringComparison.Ordinal)), Is.False);
        Assert.That(session.Answers().Select(a => a.QuestionId), Does.Contain("exemptions"));
    }
}
