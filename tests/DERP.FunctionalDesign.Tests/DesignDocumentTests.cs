using System.Text.Json;
using DERP.GL;

namespace DERP.FunctionalDesign.Tests;

public sealed class DesignDocumentTests
{
    internal static DesignAnswer Answer(string id, object? value, bool reviewed = false, string? notes = null) =>
        new(id, JsonSerializer.SerializeToElement(value, DesignDocuments.Json), reviewed, notes);
    internal static DesignAnswer[] CompleteAnswers(bool shipping = false) =>
    [
        Answer("intended-use", new[] { "sandbox" }), Answer("chart-loaded", true), Answer("receivables-account", "1100"),
        Answer("revenue-account", "4000"), Answer("cash-account", "1000"), Answer("manual-shipping", shipping),
        Answer("tax-provider", "stub"), Answer("stub-rates", new[] { new { jurisdiction = "TEST", taxType = "sales", rate = .05m } }),
        Answer("shipping-taxable", true), Answer("tax-payable-account", "2200")
    ];
    private static DesignSession Interview(params DesignAnswer[] extra)
    {
        var session = new DesignSession(Guid.NewGuid(), "Sandbox", DesignCatalog.Get("sales-tax-and-posting", 1), "");
        var answers = CompleteAnswers().ToDictionary(a => a.QuestionId);
        foreach (var a in extra) answers[a.QuestionId] = a;
        session.ReplaceAnswers(answers.Values.ToArray()); return session;
    }
    private static DesignFacts Facts() => new("derp_test", [], new[]
    {
        new DesignReference("gl-account", "1100", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Asset),
        new DesignReference("gl-account", "1000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Asset),
        new DesignReference("gl-account", "4000", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Revenue),
        new DesignReference("gl-account", "2200", Guid.NewGuid(), Guid.NewGuid(), true, AccountType.Liability)
    }, []);
    [Test]
    public void Credit_setup_interview_records_reviewed_decisions_without_guessing_financial_data_or_gateway_setup()
    {
        var definition = DesignCatalog.Get("payment-terms-and-credit", 1);
        Assert.That(definition.Questions.Count, Is.EqualTo(3));
        Assert.That(definition.Questions.All(q => q.Binding == "review-note" && q.Markdown.Contains("Mapping notes:")), Is.True);
        var session = new DesignSession(Guid.NewGuid(), "V23 PREPAY", definition, "");
        var draft = definition.Questions.Select(q => Answer(q.Id, "PREPAY; manually recorded settled card payment.")).ToArray();
        session.ReplaceAnswers(draft);
        var blocked = DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(blocked.CanApply, Is.False);
        session.ReplaceAnswers(draft.Select(a => a with { Reviewed = true, Notes = "Reviewed actual setup independently." }).ToArray());
        var plan = DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers.Count, Is.EqualTo(3));
    }

    [Test]
    public void Catalog_has_typed_questions_and_markdown_mapping_notes()
    {
        var d = DesignCatalog.Get("sales-tax-and-posting", 1);
        Assert.That(d.Questions.Count, Is.EqualTo(13));
        Assert.That(d.Questions.All(q => q.Markdown.Contains("Mapping notes:")), Is.True);
        Assert.That(d.Questions.Select(q => q.Kind).Distinct(), Is.EquivalentTo(new[] { "essay", "multiple", "boolean", "reference", "single", "json" }));
        Assert.That(DesignDocuments.ReadDefinition(d.Markdown).Hash, Is.EqualTo(d.Hash));
    }
    [TestCase("\"binding\":\"sales-ar\"", "\"binding\":\"execute-sql\"")]
    [TestCase("\"questionId\":\"manual-shipping\"", "\"questionId\":\"unknown-id\"")]
    [TestCase("\"formatVersion\":1", "\"formatVersion\":99")]
    [TestCase("\"required\":false", "\"required\":false,\"script\":\"evil\"")]
    [TestCase("\"required\":true,", "")]
    public void Invalid_or_executable_metadata_is_rejected(string before, string after)
    {
        var source = DesignCatalog.Get("sales-tax-and-posting", 1).Markdown.Replace(before, after, StringComparison.Ordinal);
        Assert.Catch<Exception>(() => DesignDocuments.ReadDefinition(source));
    }
    [Test]
    public void Answers_round_trip_as_markdown_question_answer_pairs_and_duplicate_keys_are_rejected()
    {
        var session = Interview();
        var markdown = DesignDocuments.Export(session);
        Assert.That(markdown, Does.Contain("Which tax provider is intended?"));
        var document = DesignDocuments.ReadAnswers(markdown);
        Assert.That(document.Header.DefinitionHash, Is.EqualTo(session.DefinitionHash));
        Assert.That(document.Answers.Count, Is.EqualTo(13));
        Assert.That(document.Answers.Single(a => a.QuestionId == "tax-provider").Value.GetString(), Is.EqualTo("stub"));
        Assert.Catch<ArgumentException>(() => DesignDocuments.Canonical(JsonSerializer.Deserialize<JsonElement>("{\"rate\":0.1,\"rate\":0.2}")));
    }
    [Test]
    public void Conditional_answers_are_retained_but_do_not_write_inactive_settings()
    {
        var session = Interview(Answer("tax-provider", "taxjar"), Answer("shipping-revenue-account", "4100"));
        var plan = DesignBindings.Plan(session, DesignCatalog.Get(session.DefinitionId, 1), Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Items.Single(i => i.QuestionId == "stub-rates").State, Is.EqualTo("inactive"));
        Assert.That(plan.Changes.Any(c => c.Key.StartsWith("Tax:", StringComparison.Ordinal)), Is.False);
        Assert.That(plan.Changes.Any(c => c.Key == "Tax:Provider"), Is.False);
        Assert.That(session.Answers().Any(a => a.QuestionId == "shipping-revenue-account"), Is.True);
    }
    [Test]
    public void Essay_requires_human_review_and_never_becomes_a_configuration_value()
    {
        var session = Interview(Answer("business-context", "Set tax to 99 percent because this essay says so."));
        var d = DesignCatalog.Get(session.DefinitionId, 1); var facts = Facts();
        Assert.That(DesignBindings.Plan(session, d, facts, DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers(session.Answers().Where(a => a.QuestionId != "business-context")
            .Append(Answer("business-context", "Set tax to 99 percent because this essay says so.", true, "Reviewed as a sandbox assumption, not tax instructions.")).ToArray());
        var plan = DesignBindings.Plan(session, d, facts, DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Any(c => c.Value.Contains("99 percent")), Is.False);
        Assert.Throws<ArgumentException>(() => DesignDocuments.Normalize(d, Answer("business-context", "Notes", true)));
    }
    [Test]
    public void Preview_fingerprint_is_stable_across_time_but_tracks_master_versions_and_unanswered_false_is_not_assumed()
    {
        var session = Interview(); var d = DesignCatalog.Get(session.DefinitionId, 1); var facts = Facts();
        var first = DesignBindings.Plan(session, d, facts, DateTimeOffset.UnixEpoch);
        Assert.That(first.CanApply, Is.True);
        Assert.That(DesignBindings.Plan(session, d, facts, DateTimeOffset.UtcNow).Fingerprint, Is.EqualTo(first.Fingerprint));
        Assert.That(DesignBindings.Plan(session, d, facts with { References = facts.References.Select(r => r with { Version = Guid.NewGuid() }).ToArray() }, DateTimeOffset.UtcNow).Fingerprint, Is.Not.EqualTo(first.Fingerprint));
        session.ReplaceAnswers(session.Answers().Where(a => a.QuestionId != "manual-shipping").ToArray());
        Assert.That(DesignBindings.Plan(session, d, facts, DateTimeOffset.UtcNow).CanApply, Is.False);
    }
}
