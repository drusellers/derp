namespace DERP.Abstractions;

/// <summary>Host-supplied authorization. Never infer business permissions from an audit actor.</summary>
public interface IOperationAuthorizer
{
    Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default);
}

public enum DecisionState { Passed, Failed, NotEvaluated, Unknown }
public sealed record DecisionStep(string Id, DecisionState State, string Explanation);
public sealed record DecisionNode(string Id, string Label, string Yes, string No);
public sealed record DecisionOutcome(string Id, string Label);
public sealed record DecisionEvaluation(string Outcome, IReadOnlyList<DecisionStep> Steps)
{
    // Missing metadata is allowed when reading legacy JSON, never when recording new evidence.
    public string? GraphId { get; init; }
    public int? DefinitionVersion { get; init; }
}

/// <summary>Advisory inspection, not execution. Resource/version/time identify the inspected snapshot.</summary>
public sealed record OperationPreview(Guid ResourceId, Guid Version, DateTimeOffset EvaluatedAt,
    string Operation, DecisionEvaluation Evaluation)
{
    public IReadOnlyDictionary<Guid, Guid> RelatedVersions { get; init; } = new Dictionary<Guid, Guid>();
    public string GraphId => Evaluation.GraphId ?? throw new InvalidOperationException("Preview requires a graph identity.");
    public int DefinitionVersion => Evaluation.DefinitionVersion ?? throw new InvalidOperationException("Preview requires a graph version.");
}

public sealed class DecisionEvaluationException(string graphId, DecisionEvaluation evaluation, Exception innerException)
    : Exception($"Decision evaluation failed in {graphId}.", innerException)
{
    public DecisionEvaluation Evaluation { get; } = evaluation;
}

/// <summary>A versioned, read-only description; branches used by evaluation are also exported to renderers.</summary>
public sealed record DecisionGraph(string Id, int Version, string Start,
    IReadOnlyList<DecisionNode> Nodes, IReadOnlyList<DecisionOutcome> Outcomes)
{
    public DecisionEvaluation Evaluate(Func<string, bool> decide)
    {
        Validate();
        var visited = new Dictionary<string, DecisionStep>();
        var next = Start;
        while (Nodes.SingleOrDefault(n => n.Id == next) is { } node)
        {
            if (visited.ContainsKey(node.Id)) throw new InvalidOperationException("Decision graphs must be acyclic.");
            bool passed;
            try { passed = decide(node.Id); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                visited.Add(node.Id, new(node.Id, DecisionState.Unknown, node.Label));
                throw new DecisionEvaluationException(Id, new DecisionEvaluation("error", Nodes.Select(n => visited.GetValueOrDefault(n.Id)
                    ?? new DecisionStep(n.Id, DecisionState.NotEvaluated, n.Label)).ToArray()) { GraphId = Id, DefinitionVersion = Version }, ex);
            }
            visited.Add(node.Id, new(node.Id, passed ? DecisionState.Passed : DecisionState.Failed, node.Label));
            next = passed ? node.Yes : node.No;
        }
        if (!Outcomes.Any(o => o.Id == next)) throw new InvalidOperationException("Unknown decision outcome.");
        return new DecisionEvaluation(next, Nodes.Select(n => visited.GetValueOrDefault(n.Id)
            ?? new DecisionStep(n.Id, DecisionState.NotEvaluated, n.Label)).ToArray()) { GraphId = Id, DefinitionVersion = Version };
    }

    public string ToMermaid()
    {
        Validate();
        static string Label(string value) => value.Replace("\r", " ").Replace("\n", " ").Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        var lines = new List<string> { "flowchart TD" };
        foreach (var node in Nodes)
        {
            lines.Add($"  {node.Id}{{\"{Label(node.Label)}\"}}");
            lines.Add($"  {node.Id} -->|Yes| {node.Yes}");
            lines.Add($"  {node.Id} -->|No| {node.No}");
        }
        foreach (var outcome in Outcomes) lines.Add($"  {outcome.Id}[\"{Label(outcome.Label)}\"]");
        return string.Join('\n', lines);
    }

    private void Validate()
    {
        var ids = Nodes.Select(n => n.Id).Concat(Outcomes.Select(o => o.Id)).ToArray();
        if (Version < 1 || ids.Distinct().Count() != ids.Length
            || ids.Any(id => !System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z_][A-Za-z0-9_]*$"))
            || !ids.Contains(Start) || Nodes.Any(n => !ids.Contains(n.Yes) || !ids.Contains(n.No)))
            throw new InvalidOperationException("Invalid decision graph: supply unique safe IDs, valid branches, start and version.");
    }
}
