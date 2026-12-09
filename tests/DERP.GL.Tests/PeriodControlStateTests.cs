namespace DERP.GL.Tests;

public sealed class PeriodControlStateTests
{
    [Test]
    public void Transition_matrix_has_exactly_the_reviewed_edges_and_new_graphs_do_not_invent_archives()
    {
        var edges = new HashSet<(AccountingPeriodStatus, AccountingPeriodStatus)>
        {
            (AccountingPeriodStatus.Future, AccountingPeriodStatus.Open),
            (AccountingPeriodStatus.Open, AccountingPeriodStatus.Restricted),
            (AccountingPeriodStatus.Open, AccountingPeriodStatus.Closed),
            (AccountingPeriodStatus.Restricted, AccountingPeriodStatus.Open),
            (AccountingPeriodStatus.Restricted, AccountingPeriodStatus.Closed),
            (AccountingPeriodStatus.Closed, AccountingPeriodStatus.Open),
            (AccountingPeriodStatus.Closed, AccountingPeriodStatus.PermanentlyClosed)
        };
        foreach (var before in Enum.GetValues<AccountingPeriodStatus>())
        foreach (var after in Enum.GetValues<AccountingPeriodStatus>())
            Assert.That(GlPeriodDecisions.Allows(before, after), Is.EqualTo(edges.Contains((before, after))), $"{before} → {after}");
        Assert.That(GlPeriodDecisions.Graph("ClosePeriod").Version, Is.EqualTo(2));
        Assert.That(GlPeriodDecisions.Graph("ClosePeriod", 1).Version, Is.EqualTo(1));
        Assert.That(GlPeriodDecisions.Graph("OpenPeriod").Version, Is.EqualTo(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlPeriodDecisions.Graph("OpenPeriod", 2));
    }
}
