using static DERP.FunctionalDesign.Tests.DesignDocumentTests;

namespace DERP.FunctionalDesign.Tests;

public sealed class EmailDesignTests
{
    private static readonly DesignDefinition Definition = DesignCatalog.Get("email-sending", 1);
    private static DesignSession Interview(params DesignAnswer[] answers)
    {
        var session = new DesignSession(Guid.NewGuid(), "Email setup", Definition, "Development");
        session.ReplaceAnswers(answers.Select(a => DesignDocuments.Normalize(Definition, a)).ToArray());
        return session;
    }
    private static DesignPlan Plan(DesignSession session) => DesignBindings.Plan(session, Definition,
        new("test", [], [], []), DateTimeOffset.UnixEpoch);

    [Test]
    public void Null_requires_a_decision_and_ignores_retained_directory_answers()
    {
        Assert.That(Plan(Interview()).CanApply, Is.False);
        var session = Interview(Answer("email-provider", "null"), Answer("email-directory", "/tmp/retained"));
        var plan = Plan(session);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Single().Key, Is.EqualTo("Email:Provider"));
        Assert.That(plan.Changes.Single().Value, Is.EqualTo("null"));
        Assert.That(plan.Items.Single(i => i.QuestionId == "email-directory").State, Is.EqualTo("inactive"));
        Assert.That(session.Answers().Count, Is.EqualTo(2));
    }

    [Test]
    public void Filesystem_maps_exact_settings_and_round_trips_text_without_essay_review()
    {
        var directory = Path.Combine(Path.GetTempPath(), "derp-fdd-no-effects-" + Guid.NewGuid().ToString("N"));
        var session = Interview(Answer("email-provider", "filesystem"), Answer("email-directory", directory));
        var plan = Plan(session);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes.Select(c => c.Key), Is.EquivalentTo(new[] { "Email:Provider", "Email:Directory" }));
        Assert.That(plan.Changes.All(c => c.EnvironmentName == "Development"), Is.True);
        Assert.That(Directory.Exists(directory), Is.False);
        var response = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(response.Answers.Single(a => a.QuestionId == "email-directory").Value.GetString(), Is.EqualTo(directory));
        Assert.That(Definition.Questions.All(q => q.Markdown.Contains("Mapping notes:")), Is.True);
        Assert.Throws<ArgumentException>(() => DesignDocuments.Normalize(Definition, Answer("email-directory", directory, true, "Not an essay")));
    }

    [TestCase(null)]
    [TestCase("relative/mail")]
    public void Filesystem_blocks_missing_or_invalid_directory(string? directory)
    {
        var session = Interview(Answer("email-provider", "filesystem"));
        if (directory is not null) session.ReplaceAnswers([Answer("email-provider", "filesystem"), Answer("email-directory", directory)]);
        Assert.That(Plan(session).CanApply, Is.False);
    }

    [Test]
    public void SMTP_is_recorded_but_cannot_apply_or_fall_back()
    {
        var plan = Plan(Interview(Answer("email-provider", "smtp")));
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(plan.Items.Single(i => i.QuestionId == "email-provider").Explanation, Does.Contain("not implemented"));
        Assert.Throws<ArgumentException>(() => DesignDocuments.Normalize(Definition, Answer("email-provider", "invented")));
        Assert.Throws<ArgumentException>(() => DesignDocuments.Normalize(Definition, Answer("email-directory", "/tmp/mail\nother")));
    }
}
