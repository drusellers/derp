using System.Xml.Linq;
using DERP.Processes;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class GuidedProcessFoundationTests
{
    private static ProcessDefinition Definition() => new("sample", "Sample process",
        [new("sales", "Sales"), new("finance", "Finance")],
        [new("order", "Order", "sales", 0), new("cash", "Cash", "finance", 0)],
        [new("order", "cash"), new("cash", "order"), new("cash", "cash")],
        Objectives: ["Understand independent activities."],
        Steps: [new("fulfill", "Fulfill", "order", "Physical fulfillment is not settlement.", "sales-orders", Repeatable: true),
            new("cash", "Receive cash", "cash", "Unapplied cash is not invoice settlement.", "customer-receipts", Optional: true, Repeatable: true)]);

    [Test]
    public void Registry_snapshots_metadata_accepts_alternatives_and_repeats_and_rejects_invalid_definitions()
    {
        var definition = Definition();
        var lanes = definition.Lanes.ToList();
        var registry = new ProcessRegistry([definition with { Lanes = lanes }]);
        lanes.Clear();
        Assert.That(registry.Find("sample")!.Lanes, Has.Count.EqualTo(2));
        Assert.That(registry.Find("sample")!.Steps!.All(s => s.Repeatable), Is.True);
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([definition, definition]));
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([definition with { Version = 0 }]));
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([definition with { Edges = [new("missing", "order")] }]));
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([definition with { Stages = [new("x", "Unknown lane", "missing", 0)] }]));
        Assert.Throws<ArgumentException>(() => new ProcessRegistry([definition with { Steps = [new("x", "Unknown stage", "missing", "Lesson", "accounts")] }]));
    }

    private sealed class FactsProcess(bool denied = false) : IGuidedProcess<object>
    {
        public int Reads { get; private set; }
        public ProcessDefinition Definition => GuidedProcessFoundationTests.Definition();
        public Task<object> ResolveContext(ProcessSubject subject, CancellationToken ct)
        {
            Reads++;
            if (denied) throw new UnauthorizedAccessException();
            return Task.FromResult(new object());
        }
        public Task<IReadOnlyList<StepEvaluation>> Evaluate(object context, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StepEvaluation>>([
                new("fulfill", StepReadiness.Available, StepCompletion.Partial, [], 2, 5),
                new("cash", StepReadiness.Available, StepCompletion.NotStarted, [])]);
    }
    private static readonly ProcessSubject Subject = new("sales.order", Guid.Parse("11111111-1111-4111-8111-111111111111"));

    [Test]
    public async Task Evaluation_attaches_to_existing_subject_once_per_request_without_sequencing_available_activities()
    {
        var process = new FactsProcess();
        var registry = new ProcessRegistry([process.Definition]);
        var evaluator = new ProcessEvaluator<object>(process, registry, new(true));
        var first = await evaluator.Evaluate(Subject, default);
        Assert.That(await evaluator.Evaluate(Subject, default), Is.SameAs(first));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => evaluator.Evaluate(Subject, default))));
        Assert.That(concurrent, Is.All.SameAs(first));
        Assert.That(process.Reads, Is.EqualTo(1));
        Assert.That(first.Subject, Is.EqualTo(Subject));
        Assert.That(first.Steps.Select(s => s.Readiness), Is.All.EqualTo(StepReadiness.Available));
        Assert.That(first.Steps[0].Completion, Is.EqualTo(StepCompletion.Partial));
        await new ProcessEvaluator<object>(process, registry, new(true)).Evaluate(Subject, default);
        Assert.That(process.Reads, Is.EqualTo(2), "A new request must authorize and resolve again.");
    }

    [TestCase(false, LearningMode.Guided)]
    [TestCase(true, LearningMode.Independent)]
    public void Disabled_or_independent_evaluation_never_resolves_context(bool enabled, LearningMode mode)
    {
        var process = new FactsProcess();
        var evaluator = new ProcessEvaluator<object>(process, new([process.Definition]), new(enabled, mode));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await evaluator.Evaluate(Subject, default));
        Assert.That(process.Reads, Is.Zero);
    }

    [Test]
    public void Unauthorized_subject_is_not_replaced_by_a_progress_result()
    {
        var process = new FactsProcess(denied: true);
        var evaluator = new ProcessEvaluator<object>(process, new([process.Definition]), new(true));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await evaluator.Evaluate(Subject, default));
        Assert.That(process.Reads, Is.EqualTo(1));
    }

    [Test]
    public void Operations_and_subsystems_do_not_reference_guided_processes_even_transitively()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "derp.slnx"))) directory = directory.Parent;
        var root = Path.Combine(directory!.FullName, "src");
        var projects = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories);
        var byPath = projects.ToDictionary(Path.GetFullPath, p => XDocument.Load(p).Descendants("ProjectReference")
            .Select(r => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(p)!, r.Attribute("Include")!.Value))).ToArray());
        foreach (var project in projects.Where(p => p.StartsWith(Path.Combine(root, "operations") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                     || p.StartsWith(Path.Combine(root, "subsystems") + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            var seen = new HashSet<string>();
            void Visit(string path)
            {
                if (!seen.Add(path)) return;
                Assert.That(path.StartsWith(Path.Combine(root, "processes") + Path.DirectorySeparatorChar, StringComparison.Ordinal), Is.False,
                    $"Business project {project} must not require guided process {path}.");
                foreach (var reference in byPath[path]) Visit(reference);
            }
            Visit(project);
        }
        Assert.That(typeof(ProcessRegistry).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n!.StartsWith("DERP.", StringComparison.Ordinal)), Is.EquivalentTo(new[] { "DERP.Abstractions" }), "Module declarations use dependency-light contracts, never business execution dependencies.");
    }

    [Test]
    public void Host_composes_execution_without_a_guided_process_or_session_service()
    {
        Assert.That(typeof(DERP.Web.Operations.WebBusinessOperations).GetConstructors().Single().GetParameters()
            .Select(p => p.ParameterType.Assembly.GetName().Name), Does.Not.Contain("DERP.Processes"));
        Assert.That(typeof(DERP.OrderToCash.SalesAccounting).Assembly.GetName().Name, Is.EqualTo("DERP.SalesOperations"));
        Assert.That(typeof(DERP.ProcureToPay.PurchasingAccounting).Assembly.GetName().Name, Is.EqualTo("DERP.PurchasingOperations"));
    }
}
