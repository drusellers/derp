using System.Text.Json;

namespace DERP.FunctionalDesign.Tests;

public sealed class WorkspaceNavigationDesignTests
{
    [TestCase(1, 2)]
    [TestCase(2, 3)]
    public void Workspace_interview_records_reviewed_intent_and_never_proposes_settings(int version, int questionCount)
    {
        var definition = DesignCatalog.Get("workspace-navigation", version);
        Assert.That(DesignBindings.ConfigurationKeysFor(definition), Is.Empty);
        Assert.That(definition.Questions.All(q => q.Binding == "review-note" && q.Markdown.Contains("Mapping notes:")), Is.True);
        Assert.That(definition.Markdown, Does.Contain("/settings/workspaces"));
        var session = new DesignSession(Guid.NewGuid(), "Shared navigation", definition, "");
        var answers = definition.Questions.Select(q => new DesignAnswer(q.Id, JsonSerializer.SerializeToElement("Sales uses the sales workspace."))).ToArray();
        session.ReplaceAnswers(answers);
        var facts = new DesignFacts("derp_test", [], [], []);
        Assert.That(DesignBindings.Plan(session, definition, facts, DateTimeOffset.UtcNow).CanApply, Is.False);
        session.ReplaceAnswers(answers.Select(a => a with { Reviewed = true, Notes = "Reviewed; apply the arrangement explicitly in the editor." }).ToArray());
        var plan = DesignBindings.Plan(session, definition, facts, DateTimeOffset.UtcNow);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        var roundTrip = DesignDocuments.ReadAnswers(DesignDocuments.Export(session));
        Assert.That(roundTrip.Answers, Has.Count.EqualTo(questionCount));
        Assert.That(roundTrip.Answers.All(a => a.Reviewed), Is.True);
        Assert.That(DesignDocuments.ReadDefinition(definition.Markdown).Hash, Is.EqualTo(definition.Hash));
    }
}
