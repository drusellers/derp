using DERP.Abstractions;

namespace DERP.GL;

public static class GlPeriodDecisions
{
    public static DecisionGraph Graph(string operation, int version = 1)
    {
        if (version != 1) throw new ArgumentOutOfRangeException(nameof(version));
        var (label, outcome) = operation switch
        {
            "CreateYear" => ("The year has not been configured?", "created"),
            "ClosePeriod" => ("The period is open?", "closed"),
            "ReopenPeriod" => ("The period is closed?", "reopened"),
            _ => throw new ArgumentException("Unknown accounting-period operation.")
        };
        return new(operation, version, "permitted",
            [new("permitted", "The actor may perform this operation?", "state", "denied"),
             new("state", label, outcome, "blocked")],
            [new(outcome, outcome), new("denied", "Operation denied"), new("blocked", "Period state blocks this operation")]);
    }

    internal static DecisionEvaluation Evaluate(string operation, bool permitted, bool state) =>
        Graph(operation).Evaluate(id => id == "permitted" ? permitted : state);
}
