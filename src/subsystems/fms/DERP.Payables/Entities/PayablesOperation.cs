using DERP.Abstractions;
using DERP.Data;
using System.Text.Json;

namespace DERP.Payables;

/// <summary>Immutable evidence and canonical caller request for all Payables commands.</summary>
public sealed class PayablesOperation : Entity<Guid>
{
    private PayablesOperation() { }
    public PayablesOperation(Guid id, Guid resourceId, string operation, string request, string actor,
        DateTimeOffset at, DecisionEvaluation evaluation, string evidenceJson)
    {
        Rules.Id(id); Rules.Id(resourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (actor.Length > 200) throw new ArgumentException("Actor must fit 200 characters.");
        Id = id; ResourceId = resourceId; Operation = operation; Request = request; Actor = actor;
        if (evaluation.GraphId != operation || evaluation.DefinitionVersion is not > 0)
            throw new ArgumentException("Evidence must identify the evaluated operation and definition version.");
        DefinitionVersion = evaluation.DefinitionVersion.Value;
        At = at.ToUniversalTime(); TraceJson = JsonSerializer.Serialize(evaluation); EvidenceJson = evidenceJson;
    }
    public long Sequence { get; private set; }
    public Guid ResourceId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public int DefinitionVersion { get; private set; }
    public string TraceJson { get; private set; } = "";
    public string EvidenceJson { get; private set; } = "";
    public DecisionEvaluation Evaluation() => JsonSerializer.Deserialize<DecisionEvaluation>(TraceJson)!;
}
