using DERP.Data;
using DERP.Abstractions;
using System.Text.Json;

namespace DERP.FunctionalDesign;

public sealed class DesignSession : Entity<Guid>
{
    private DesignSession() { }
    internal DesignSession(Guid id, string name, DesignDefinition definition, string environment)
    {
        Id = id; Name = name; DefinitionId = definition.Header.Id; DefinitionVersion = definition.Header.Version;
        DefinitionHash = definition.Hash; DefinitionMarkdown = definition.Markdown; EnvironmentName = environment;
    }
    public string Name { get; private set; } = "";
    public string DefinitionId { get; private set; } = "";
    public int DefinitionVersion { get; private set; }
    public string DefinitionHash { get; private set; } = "";
    public string DefinitionMarkdown { get; private set; } = "";
    public string EnvironmentName { get; private set; } = "";
    public string AnswersJson { get; private set; } = "[]";
    public string? LastAppliedFingerprint { get; private set; }
    public string Status { get; private set; } = "Draft";
    public IReadOnlyList<DesignAnswer> Answers() => JsonSerializer.Deserialize<DesignAnswer[]>(AnswersJson, DesignDocuments.Json)!;
    internal void ReplaceAnswers(IReadOnlyList<DesignAnswer> answers)
    { AnswersJson = JsonSerializer.Serialize(answers.OrderBy(a => a.QuestionId).ToArray(), DesignDocuments.Json); Status = "Draft"; }
    internal void Applied(string fingerprint) { LastAppliedFingerprint = fingerprint; Status = "DatabaseConfigured"; }
}

public sealed class DesignOperation : Entity<Guid>
{
    private DesignOperation() { }
    internal DesignOperation(Guid id, Guid sessionId, string verb, string request, string actor, object result, object evidence, DecisionEvaluation evaluation)
    {
        Id = id; SessionId = sessionId; Operation = verb; Request = request; Actor = actor;
        ResultJson = JsonSerializer.Serialize(result, DesignDocuments.Json); EvidenceJson = JsonSerializer.Serialize(evidence, DesignDocuments.Json);
        EvaluationJson = JsonSerializer.Serialize(evaluation, DesignDocuments.Json);
    }
    public long Sequence { get; private set; }
    public Guid SessionId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public string ResultJson { get; private set; } = "";
    public string EvidenceJson { get; private set; } = "";
    public string EvaluationJson { get; private set; } = "";
}

public sealed record CreateDesign(Guid CommandId, Guid SessionId, string Name, string DefinitionId, int DefinitionVersion, string EnvironmentName = "");
public sealed record SaveDesignAnswers(Guid CommandId, Guid ExpectedVersion, IReadOnlyList<DesignAnswer> Answers);
public sealed record ImportDesignAnswers(Guid CommandId, string Markdown);
public sealed record ApplyDesign(Guid CommandId, Guid ExpectedVersion, string PlanFingerprint);
public sealed record DesignCommandResult(Guid CommandId, Guid SessionId, Guid Version, string Status, DecisionEvaluation Evaluation);
public sealed record DesignDetail(DesignSession Session, DesignDefinition Definition, IReadOnlyList<DesignOperation> History);

public static class DesignGraphs
{
    public static DecisionGraph Get(string verb, int version = 1)
    {
        if (version != 1) throw new ArgumentException("Unknown FDD graph version.");
        (string Id, string Label)[] gates = verb switch
        {
            "CreateDesign" => [("valid", "Valid definition, name and session identity?")],
            "SaveDesignAnswers" => [("version", "Interview version is current?"), ("answers", "Typed answers and any required human approvals are valid?")],
            "ApplyDesign" => [("version", "Interview version is current?"), ("ready", "All active answers and data prerequisites are satisfied?"), ("reviewed", "Current plan matches the reviewed fingerprint?")],
            _ => throw new ArgumentException("Unknown FDD operation.")
        };
        var outcome = verb == "CreateDesign" ? "created" : verb == "SaveDesignAnswers" ? "answered" : "applied";
        return new(verb, version, "permitted", new[] { new DecisionNode("permitted", "Actor may perform this operation?", gates[0].Id, "denied") }
            .Concat(gates.Select((g,i) => new DecisionNode(g.Id, g.Label, i + 1 == gates.Length ? outcome : gates[i + 1].Id, "blocked"))).ToArray(),
            [new(outcome, outcome), new("blocked", "Resolve stale or incomplete design inputs"), new("denied", "Permission denied")]);
    }
}
