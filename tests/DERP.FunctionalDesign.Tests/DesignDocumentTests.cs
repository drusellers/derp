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
    [TestCase("1100", true)]
    [TestCase("4000", false)]
    [TestCase("missing", false)]
    public void Existing_scoped_mappings_are_checked_without_fabricating_answers(string number, bool completed)
    {
        var definition = DesignCatalog.Get("sales-tax-and-posting", 1);
        var session = new DesignSession(Guid.NewGuid(), "Existing setup", definition, "Development");
        DERP.Configuration.ConfigurationEntry Entry(string value, string scope) => new()
        {
            Key = "Sales:Accounts:Receivables", NormalizedKey = DERP.Configuration.ConfigurationKeys.NormalizeKey("Sales:Accounts:Receivables"),
            Value = value, EnvironmentName = scope,
        };
        var facts = Facts() with { Configuration = [Entry("1100", ""), Entry(number, "Development"), Entry("4000", "Production")] };
        var plan = DesignBindings.Plan(session, definition, facts, DateTimeOffset.UtcNow);
        var current = plan.ExistingConfiguration.Single(c => c.QuestionId == "receivables-account");
        Assert.That(current.Completed, Is.EqualTo(completed));
        Assert.That(current.Value, Is.EqualTo(number));
        Assert.That(current.SourceEnvironment, Is.EqualTo("Development"));
        Assert.That(plan.Items.Single(i => i.QuestionId == "receivables-account").State, Is.EqualTo(completed ? "completed" : "unanswered"));
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(session.Answers(), Is.Empty);
        var changed = DesignBindings.Plan(session, definition, facts with { References = facts.References
            .Select(r => r.Number == "1100" ? r with { IsActive = false, Version = Guid.NewGuid() } : r).ToArray() }, DateTimeOffset.UtcNow);
        Assert.That(changed.ExistingConfiguration.Single(c => c.QuestionId == "receivables-account").Completed, Is.False);
        Assert.That(changed.Fingerprint, Is.Not.EqualTo(plan.Fingerprint));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void Edi_enrollment_records_reviewed_intent_without_creating_profiles_or_enabling_transport(int version)
    {
        var definition = DesignCatalog.Get("edi-partner-enrollment", version);
        Assert.That(definition.Questions.Select(q => q.Id),
            Is.EqualTo(version < 4 ? new[] { "partner-identifiers", "envelope-and-documents", "storage-and-verification" }
                : new[] { "partner-identifiers", "envelope-and-documents", "item-reference-policy", "location-reference-policy", "storage-and-verification" }));
        Assert.That(definition.Questions.All(q => q.Binding == "review-note" && q.Markdown.Contains("Mapping notes:")), Is.True);
        var session = new DesignSession(Guid.NewGuid(), "Offline EDI setup", definition, "");
        var answers = definition.Questions.Select(q => Answer(q.Id, "Verified independently.")).ToArray();
        session.ReplaceAnswers(answers);
        Assert.That(DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers(answers.Select(a => a with { Reviewed = true, Notes = "Offline profile inspected; live delivery unsupported." }).ToArray());
        var plan = DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers.Count, Is.EqualTo(definition.Questions.Count));
    }

    [Test]
    public void Purchase_supplier_pricing_records_reviewed_intent_without_applying_catalog_values()
    {
        var definition = DesignCatalog.Get("purchase-supplier-pricing", 1);
        Assert.That(definition.Questions.Select(q => q.Id),
            Is.EqualTo(new[] { "supplier-catalog", "price-defaults-and-overrides", "preferred-source", "demo-values-reviewed" }));
        Assert.That(definition.Questions.All(q => q.Binding == "review-note" && q.Markdown.Contains("Mapping notes:")), Is.True);
        var session = new DesignSession(Guid.NewGuid(), "Supplier review", definition, "");
        session.ReplaceAnswers(definition.Questions.Select(q => Answer(q.Id, "Checked independently.")).ToArray());
        Assert.That(DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers(definition.Questions.Select(q => Answer(q.Id, "Checked independently.", true, "Buyer reviewed.")).ToArray());
        var plan = DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
    }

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
    public void Sales_pricing_interview_requires_review_and_does_not_invent_configuration()
    {
        var definition = DesignCatalog.Get("sales-line-pricing", 2);
        Assert.That(definition.Questions.All(q => q.Binding == "review-note" && q.Markdown.Contains("Mapping notes:")), Is.True);
        var session = new DesignSession(Guid.NewGuid(), "Item pricing", definition, "");
        var answers = definition.Questions.Select(q => Answer(q.Id, "Verified item standard prices; overrides are explicit.")).ToArray();
        session.ReplaceAnswers(answers);
        Assert.That(DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers(answers.Select(a => a with { Reviewed = true, Notes = "Reviewed item maintenance and blank versus zero behavior." }).ToArray());
        var plan = DesignBindings.Plan(session, definition, Facts(), DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(DesignDocuments.ReadAnswers(DesignDocuments.Export(session)).Answers.Count, Is.EqualTo(2));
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
