using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;

namespace DERP.GL;

/// <summary>Immutable command receipt. Identity is the caller's stable command UUID.</summary>
public sealed class PeriodOperation : Entity<Guid>
{
    private PeriodOperation() { }

    internal PeriodOperation(Guid commandId, int year, Guid? periodId, string operation, string request,
        string actor, DateTimeOffset occurredAt, string reason, AccountingPeriodStatus? before,
        AccountingPeriodStatus after, Guid? resultingVersion, DecisionEvaluation evaluation)
    {
        Id = commandId;
        Year = year;
        PeriodId = periodId;
        Operation = operation;
        Request = request;
        Actor = actor;
        OccurredAt = occurredAt;
        Reason = reason;
        Before = before;
        After = after;
        ResultingVersion = resultingVersion;
        EvaluationJson = JsonSerializer.Serialize(evaluation);
    }

    public long Sequence { get; private set; }
    public int Year { get; private set; }
    public Guid? PeriodId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public DateTimeOffset OccurredAt { get; private set; }
    public string Reason { get; private set; } = "";
    public AccountingPeriodStatus? Before { get; private set; }
    public AccountingPeriodStatus After { get; private set; }
    public Guid? ResultingVersion { get; private set; }
    public string EvaluationJson { get; private set; } = "";
    public DecisionEvaluation Evaluation => JsonSerializer.Deserialize<DecisionEvaluation>(EvaluationJson)!;
}
