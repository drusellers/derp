namespace DERP.Planning.Tests;

public sealed class ShortagePolicyTests
{
    private static readonly DateOnly Today = new(2026, 10, 20);
    private static PlanningDemand Demand(decimal quantity, int days = 0) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Today.AddDays(days), quantity);
    private static PlanningSupply Supply(decimal quantity, int days = 0) => new(PlanningSupplyKind.PurchaseOrderLine, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Today.AddDays(days), quantity);

    [Test]
    public void Multiple_sales_orders_share_supply_once_in_need_date_order()
    {
        var earlier = Demand(15, 1); var later = Demand(20, 3); var final = Demand(15, 5);
        var result = ShortagePolicy.Calculate(Today, [final, later, earlier], [Supply(20)], []);
        Assert.That(result.Demand.Select(d => d.Shortage), Is.EqualTo(new[] { 0m, 15m, 15m }));
        Assert.That(result.TotalShortage, Is.EqualTo(30));
        Assert.That(result.UnusedSupply.Single().Remaining, Is.Zero);
    }

    [Test]
    public void Late_receipt_cannot_cover_earlier_need_but_remains_available_for_later_demand()
    {
        var early = Demand(10, 1); var later = Demand(10, 5);
        var result = ShortagePolicy.Calculate(Today, [early, later], [Supply(10, 3)], []);
        Assert.That(result.Demand.Select(d => d.Shortage), Is.EqualTo(new[] { 10m, 0m }));
        Assert.That(result.TotalShortage, Is.EqualTo(10), "Do not buy twice by consuming late supply against a shortage already assumed replenished.");
    }

    [Test]
    public void Partial_coverage_and_same_day_supply_are_included_without_mutating_inputs()
    {
        var demand = new[] { Demand(15, 3) }; var supply = new[] { Supply(4), Supply(6, 3), Supply(100, 4) };
        var first = ShortagePolicy.Calculate(Today, demand, supply, []);
        var repeated = ShortagePolicy.Calculate(Today, demand, supply, []);
        Assert.That(first.Demand.Single().Covered, Is.EqualTo(10));
        Assert.That(first.TotalShortage, Is.EqualTo(5));
        Assert.That(repeated.TotalShortage, Is.EqualTo(5));
        Assert.That(first.Demand.Single().Sources.Sum(s => s.Quantity), Is.EqualTo(10));
        Assert.That(supply.Sum(s => s.Quantity), Is.EqualTo(110));
    }

    [Test]
    public void Lead_time_options_explain_order_cutoffs_and_overdue_demand_is_needed_today()
    {
        var vendor = Guid.NewGuid();
        var result = ShortagePolicy.Calculate(Today, [Demand(5, -3)], [], [new(vendor, Guid.NewGuid(), 4)]);
        var row = result.Demand.Single();
        Assert.That(row.Demand.NeedDate, Is.EqualTo(Today.AddDays(-3)));
        Assert.That(row.EffectiveNeedDate, Is.EqualTo(Today));
        Assert.That(row.Purchasing.Single().OrderBy, Is.EqualTo(Today.AddDays(-4)));
        Assert.That(row.Purchasing.Single().ExpediteRequired, Is.True);
    }

    [Test]
    public void Tied_need_dates_are_deterministic_regardless_of_input_order()
    {
        var a = Demand(4, 1); var b = Demand(4, 1); var supply = new[] { Supply(5) };
        var first = ShortagePolicy.Calculate(Today, [a, b], supply, []);
        var second = ShortagePolicy.Calculate(Today, [b, a], supply, []);
        Assert.That(first.Demand.Select(d => (d.Demand.LineId, d.Covered, d.Shortage)),
            Is.EqualTo(second.Demand.Select(d => (d.Demand.LineId, d.Covered, d.Shortage))));
    }

    [Test]
    public void Supply_kind_ties_preserve_ordinal_name_order_not_enum_order()
    {
        var supply = Enum.GetValues<PlanningSupplyKind>()
            .Select(kind => Supply(5) with { Kind = kind }).ToArray();
        var result = ShortagePolicy.Calculate(Today, [Demand(11)], supply, []);
        Assert.That(result.Demand.Single().Sources.Select(s => s.Kind), Is.EqualTo(new[]
        {
            PlanningSupplyKind.DraftPurchaseIntent, PlanningSupplyKind.OnHand, PlanningSupplyKind.PurchaseOrderLine
        }));
        Assert.That(result.Demand.Single().Sources.Select(s => s.Quantity), Is.EqualTo(new[] { 5m, 5m, 1m }));
    }

    [Test]
    public void Undefined_supply_kinds_are_rejected()
    {
        var supply = Supply(5) with { Kind = (PlanningSupplyKind)999 };
        Assert.Throws<ArgumentException>(() => ShortagePolicy.Calculate(Today, [], [supply], []));
    }

    [Test]
    public void Empty_demand_retains_unused_supply_and_duplicate_facts_are_rejected()
    {
        Assert.That(ShortagePolicy.Calculate(Today, [], [Supply(8)], []).UnusedSupply.Single().Remaining, Is.EqualTo(8));
        var row = Demand(3);
        Assert.Throws<ArgumentException>(() => ShortagePolicy.Calculate(Today, [row, row], [], []));
        var supply = Supply(5);
        Assert.Throws<ArgumentException>(() => ShortagePolicy.Calculate(Today, [], [supply, supply], []));
    }
}
