using System.Collections.Frozen;

namespace DERP.Processes;

/// <summary>Validated, immutable startup metadata. Discovery never resolves subjects or reads business data.</summary>
public sealed class ProcessRegistry
{
    private readonly FrozenDictionary<string, ProcessDefinition> definitions;
    public ProcessRegistry(IEnumerable<ProcessDefinition> registrations)
    {
        var entries = registrations.Select(Snapshot).ToArray();
        if (entries.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != entries.Length)
            throw new ArgumentException("Process keys must be unique.");
        definitions = entries.ToFrozenDictionary(d => d.Id, StringComparer.Ordinal);
    }
    public IReadOnlyList<ProcessDefinition> All => definitions.Values.OrderBy(d => d.Label, StringComparer.Ordinal).ToArray();
    public ProcessDefinition? Find(string key) => definitions.GetValueOrDefault(key);

    private static ProcessDefinition Snapshot(ProcessDefinition definition)
    {
        Key(definition.Id);
        if (definition.Version < 1 || string.IsNullOrWhiteSpace(definition.Label) || definition.Lanes.Count == 0 || definition.Stages.Count == 0)
            throw new ArgumentException("Processes require a version, title, lanes and stages.");
        var lanes = Keys(definition.Lanes.Select(l => l.Id));
        var stages = Keys(definition.Stages.Select(s => s.Id));
        var steps = definition.Steps ?? [];
        Keys(steps.Select(s => s.Key));
        if (definition.Lanes.Any(l => string.IsNullOrWhiteSpace(l.Label))
            || definition.Stages.Any(s => !lanes.Contains(s.Lane) || s.Column < 0 || s.Column > 63 || string.IsNullOrWhiteSpace(s.Label))
            || definition.Lanes.Count > 32 || definition.Stages.Count > 128 || steps.Count > 128
            || definition.Stages.GroupBy(s => (s.Lane, s.Column)).Any(g => g.Count() > 1)
            || definition.Edges.Any(e => !stages.Contains(e.From) || !stages.Contains(e.To))
            || steps.Any(s => !stages.Contains(s.Stage) || string.IsNullOrWhiteSpace(s.Title) || string.IsNullOrWhiteSpace(s.Lesson)))
            throw new ArgumentException("Invalid process stages, transitions or steps.");
        foreach (var step in steps)
        {
            if (step.DestinationId is { } destination) Key(destination);
            if (step.UnavailableReason is not null && (string.IsNullOrWhiteSpace(step.UnavailableReason) || step.DestinationId is not null || step.Operation is not null))
                throw new ArgumentException("Unavailable steps need a capability explanation and must not advertise executable destinations.");
        }
        // Cycles, branches and multiple outgoing transitions are intentional. No topological execution gate.
        return definition with
        {
            Lanes = Array.AsReadOnly(definition.Lanes.ToArray()), Stages = Array.AsReadOnly(definition.Stages.ToArray()),
            Edges = Array.AsReadOnly(definition.Edges.ToArray()), Steps = Array.AsReadOnly(steps.ToArray()),
            Objectives = Array.AsReadOnly((definition.Objectives ?? []).ToArray())
        };
    }
    private static HashSet<string> Keys(IEnumerable<string> values)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values) { Key(value); if (!keys.Add(value)) throw new ArgumentException("Process metadata keys must be unique."); }
        return keys;
    }
    private static void Key(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 120 || !char.IsAsciiLetterOrDigit(value[0])
            || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')))
            throw new ArgumentException("A stable process metadata key is required.");
    }
}

/// <summary>Register scoped to one request. Never retain contexts or authorization across requests.</summary>
public sealed class ProcessEvaluator<TContext>(IGuidedProcess<TContext> process, ProcessRegistry registry, ProcessPresentation presentation)
{
    private readonly Dictionary<ProcessSubject, Task<ProcessEvaluation>> evaluations = [];
    private readonly Dictionary<ProcessSubject, Task<TContext>> contexts = [];
    private readonly object cacheLock = new();
    private void Validate(ProcessSubject subject, CancellationToken ct)
    {
        if (!presentation.Visible) throw new InvalidOperationException("Guided processes are disabled.");
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(subject.Type) || subject.Type.Length > 120 || subject.Id == Guid.Empty)
            throw new ArgumentException("A real business subject is required.");
    }
    public Task<TContext> Context(ProcessSubject subject, CancellationToken ct)
    {
        Validate(subject, ct);
        lock (cacheLock)
        {
            if (contexts.TryGetValue(subject, out var existing)) return existing;
            if (contexts.Count >= 32) throw new InvalidOperationException("Too many process subjects in one request.");
            return contexts[subject] = process.ResolveContext(subject, ct);
        }
    }
    public Task<ProcessEvaluation> Evaluate(ProcessSubject subject, CancellationToken ct)
    {
        Validate(subject, ct);
        lock (cacheLock)
        {
            if (evaluations.TryGetValue(subject, out var existing)) return existing;
            if (evaluations.Count >= 32) throw new InvalidOperationException("Too many process subjects in one request.");
            return evaluations[subject] = Load(subject, ct);
        }
    }
    private async Task<ProcessEvaluation> Load(ProcessSubject subject, CancellationToken ct)
    {
        var definition = registry.Find(process.Definition.Id)
            ?? throw new InvalidOperationException("The guided process is not registered.");
        if (definition.Version != process.Definition.Version) throw new InvalidOperationException("Process definition version mismatch.");
        var context = await Context(subject, ct); // Resolver authorizes; failures propagate, never imply completion.
        var steps = await process.Evaluate(context, ct);
        var keys = definition.Steps!.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        if (steps.Count != keys.Count || steps.Select(s => s.StepKey).Distinct(StringComparer.Ordinal).Count() != steps.Count
            || steps.Any(s => !keys.Contains(s.StepKey)))
            throw new InvalidOperationException("Evaluation must describe every defined step exactly once.");
        return new(definition.Id, definition.Version, subject,
            Array.AsReadOnly(steps.Select(s => s with { Blockers = Array.AsReadOnly(s.Blockers.ToArray()) }).ToArray()),
            steps.FirstOrDefault(step => step.Readiness == StepReadiness.Available && step.Completion != StepCompletion.Completed)?.StepKey);
    }
}
