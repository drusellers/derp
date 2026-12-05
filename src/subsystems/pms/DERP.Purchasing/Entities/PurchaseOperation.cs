using DERP.Data;
using DERP.Abstractions;
using System.Text.Json;

namespace DERP.Purchasing;

public enum PurchaseOrderStatus { Draft = 0, Accepted = 1, Rejected = 2, Cancelled = 3, Closed = 4, PendingApproval = 5 }

/// <summary>Immutable command receipt. Kept with its order, in the same transaction as its effects.</summary>
public sealed class PurchaseOperation : Entity<Guid>
{
    private PurchaseOperation() { }
    public PurchaseOperation(Guid id, Guid orderId, string operation, string request, string actor,
        DateTimeOffset at, PurchaseOrderStatus before, PurchaseOrderStatus after, DecisionEvaluation evaluation, Guid orderVersion, string evidenceJson)
    {
        if (id == Guid.Empty || orderId == Guid.Empty) throw new ArgumentException("Command and order IDs are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (actor.Length > 200) throw new ArgumentException("Actor must fit 200 characters.");
        Id = id; PurchaseOrderId = orderId; Operation = operation; Request = request; Actor = actor;
        At = at.ToUniversalTime(); Before = before; After = after;
        if (evaluation.GraphId != operation || evaluation.DefinitionVersion is not > 0)
            throw new ArgumentException("Evidence must identify the evaluated operation and definition version.");
        DefinitionVersion = evaluation.DefinitionVersion.Value;
        Outcome = evaluation.Outcome; TraceJson = JsonSerializer.Serialize(evaluation);
        OrderVersion = orderVersion; EvidenceJson = evidenceJson;
    }
    public long Sequence { get; private set; }
    public Guid OrderVersion { get; private set; }
    public string EvidenceJson { get; private set; } = string.Empty;
    public Guid PurchaseOrderId { get; private set; }
    public string Operation { get; private set; } = string.Empty;
    public string Request { get; private set; } = string.Empty;
    public string Actor { get; private set; } = string.Empty;
    public DateTimeOffset At { get; private set; }
    public PurchaseOrderStatus Before { get; private set; }
    public PurchaseOrderStatus After { get; private set; }
    public int DefinitionVersion { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public string TraceJson { get; private set; } = string.Empty;
    public DecisionEvaluation Evaluation() => JsonSerializer.Deserialize<DecisionEvaluation>(TraceJson)!;
}
