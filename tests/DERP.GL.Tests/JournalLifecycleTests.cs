namespace DERP.GL.Tests;

public sealed class JournalLifecycleTests
{
    [TestCase("Create")]
    [TestCase("Append")]
    [TestCase("Validate")]
    [TestCase("Post")]
    [TestCase("Cancel")]
    [TestCase("Reverse")]
    public void Lifecycle_graph_is_exportable_versioned_and_used_for_evaluation(string verb)
    {
        var graph = GlJournalDecisions.Graph(verb);
        Assert.That(graph.ToMermaid(), Does.StartWith("flowchart"));
        var evaluation = graph.Evaluate(_ => true);
        Assert.That(evaluation.Outcome, Is.EqualTo("allowed"));
        Assert.That(evaluation.GraphId, Is.EqualTo(verb + "Journal")); Assert.That(evaluation.DefinitionVersion, Is.EqualTo(1));
        Assert.That(GlJournalDecisions.Graph(verb + "Journal").ToMermaid(), Is.EqualTo(graph.ToMermaid()));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlJournalDecisions.Graph(verb, 2));
    }

    [Test]
    public void Source_effect_and_occurrence_identity_are_explicit_and_invalid_dates_do_not_mutate_a_draft()
    {
        var journal = new JournalEntry(new(2026, 2, 1), "Business date", occurrenceDate: new(2026, 1, 30));
        Assert.That(journal.OccurrenceDate, Is.EqualTo(new DateOnly(2026, 1, 30)));
        Assert.That(journal.SourceEffect, Is.EqualTo("original"));
        Assert.Throws<ArgumentException>(() => new JournalEntry(new(2026, 2, 1), "Bad effect", sourceEffect: " "));
        Assert.Throws<ArgumentException>(() => new JournalEntry(new(2026, 2, 1), "Bad occurrence", occurrenceDate: default(DateOnly)));
    }
}
