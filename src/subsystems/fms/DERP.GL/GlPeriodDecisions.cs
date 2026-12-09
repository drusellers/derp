using DERP.Abstractions;

namespace DERP.GL;

public static class GlPeriodDecisions
{
    public static IReadOnlyList<string> Operations { get; } = Array.AsReadOnly(new[]
        { "OpenPeriod", "RestrictPeriod", "ClosePeriod", "ReopenPeriod", "PermanentlyClosePeriod" });

    public static AccountingPeriodStatus Target(string operation) => operation switch
    {
        "OpenPeriod" or "ReopenPeriod" => AccountingPeriodStatus.Open,
        "RestrictPeriod" => AccountingPeriodStatus.Restricted,
        "ClosePeriod" => AccountingPeriodStatus.Closed,
        "PermanentlyClosePeriod" => AccountingPeriodStatus.PermanentlyClosed,
        _ => throw new ArgumentException("Unknown accounting-period transition.")
    };

    public static bool Allows(AccountingPeriodStatus before, AccountingPeriodStatus after) => (before, after) switch
    {
        (AccountingPeriodStatus.Future, AccountingPeriodStatus.Open) => true,
        (AccountingPeriodStatus.Open, AccountingPeriodStatus.Restricted or AccountingPeriodStatus.Closed) => true,
        (AccountingPeriodStatus.Restricted, AccountingPeriodStatus.Open or AccountingPeriodStatus.Closed) => true,
        (AccountingPeriodStatus.Closed, AccountingPeriodStatus.Open or AccountingPeriodStatus.PermanentlyClosed) => true,
        _ => false
    };

    internal static bool StateMatches(LedgerPeriod period, string operation) =>
        Allows(period.Status, Target(operation))
        && (operation == "ReopenPeriod" ? period.Status == AccountingPeriodStatus.Closed
            : operation != "OpenPeriod" || period.Status != AccountingPeriodStatus.Closed);

    public static DecisionGraph Graph(string operation, int? version = null)
    {
        var current = operation is "CreateYear" or "ClosePeriod" or "ReopenPeriod" ? 2 : 1;
        var definitionVersion = version ?? current;
        if (definitionVersion < 1 || definitionVersion > current) throw new ArgumentOutOfRangeException(nameof(version));
        var (label, outcome) = operation switch
        {
            "CreateYear" => ("The year has not been configured?", "created"),
            "ClosePeriod" => (definitionVersion == 1 ? "The period is open?" : "The period is open or restricted?", "closed"),
            "ReopenPeriod" => ("The period is closed?", "reopened"),
            "OpenPeriod" => ("The period is future or restricted?", "opened"),
            "RestrictPeriod" => ("The period is open?", "restricted"),
            "PermanentlyClosePeriod" => ("The period is closed?", "permanently_closed"),
            _ => throw new ArgumentException("Unknown accounting-period operation.")
        };
        return new(operation, definitionVersion, "permitted",
            [new("permitted", "The actor may perform this operation?", "state", "denied"),
             new("state", label, outcome, "blocked")],
            [new(outcome, outcome), new("denied", "Operation denied"), new("blocked", "Period state blocks this operation")]);
    }

    internal static DecisionEvaluation Evaluate(string operation, bool permitted, bool state) =>
        Graph(operation).Evaluate(id => id == "permitted" ? permitted : state);
}
