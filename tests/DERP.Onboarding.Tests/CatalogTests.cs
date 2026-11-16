using System.Text.Json;
using DERP.Abstractions.Onboarding;

namespace DERP.Onboarding.Tests;

public sealed class CatalogTests
{
    internal sealed class Contributor(string module, params OnboardingItemDefinition[] items) : IOnboardingContributor
    {
        public string ModuleId => module;
        public IEnumerable<OnboardingSectionDefinition> GetSections() => [new() { Id = module + ".setup", Title = module, Items = items }];
    }
    internal static OnboardingItemDefinition Item(string id, params string[] dependencies) =>
        new() { Id = id, Title = id, Kind = OnboardingItemKind.Task, Dependencies = dependencies };
    [Test]
    public void Catalog_rejects_duplicates_missing_dependencies_and_cycles()
    {
        Assert.Throws<ArgumentException>(() => new OnboardingCatalog([new Contributor("GL"), new Contributor("GL")]).Snapshot());
        Assert.Throws<ArgumentException>(() => new OnboardingCatalog([new Contributor("GL", Item("x"), Item("x"))]).Snapshot());
        Assert.Throws<ArgumentException>(() => new OnboardingCatalog([new Contributor("GL", Item("x", "missing"))]).Snapshot());
        Assert.Throws<ArgumentException>(() => new OnboardingCatalog([new Contributor("GL", Item("x", "y"), Item("y", "x"))]).Snapshot());
    }
    [Test]
    public void Catalog_copies_metadata_and_allows_cross_module_dependencies()
    {
        var deps = new List<string> { "gl.chart" };
        var catalog = new OnboardingCatalog([new Contributor("AR", Item("ar.setup") with { Dependencies = deps }), new Contributor("GL", Item("gl.chart"))]);
        var snapshot = catalog.Snapshot(); deps.Clear();
        Assert.That(snapshot.Single(s => s.ModuleId == "AR").Section.Items.Single().Dependencies, Is.EqualTo(new[] { "gl.chart" }));
    }
    [Test]
    public void Typed_answers_are_explicit_and_bounded()
    {
        var question = Item("question") with { Kind = OnboardingItemKind.Question, AnswerKind = OnboardingAnswerKind.Boolean };
        OnboardingCatalog.Validate(question);
        OnboardingCatalog.Answer(question, JsonSerializer.SerializeToElement(false));
        Assert.Throws<ArgumentException>(() => OnboardingCatalog.Answer(question, JsonSerializer.SerializeToElement("false")));
        Assert.Throws<ArgumentException>(() => OnboardingCatalog.Validate(question with { Version = 0 }));
        Assert.Throws<ArgumentException>(() => OnboardingCatalog.Validate(question with { AnswerKind = OnboardingAnswerKind.SingleChoice }));
    }
}
