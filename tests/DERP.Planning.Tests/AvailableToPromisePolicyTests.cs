namespace DERP.Planning.Tests;

public sealed class AvailableToPromisePolicyTests
{
    private static readonly DateOnly Today = new(2026, 10, 30);

    [Test]
    public void Protects_all_demand_and_nets_partial_receipts_by_date()
    {
        var warehouse = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(warehouse, 10, 15)],
            [(warehouse, Today.AddDays(2), 3), (warehouse, Today.AddDays(4), 8)]);
        Assert.That(result.Select(r => r.Quantity), Is.EqualTo(new[] { 0m, 0m, 6m }));
        Assert.That(result.Select(r => r.Date), Is.Ordered);
    }

    [Test]
    public void Does_not_offset_one_warehouses_demand_with_another_warehouses_stock()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(a, 10, 15), (b, 8, 0)], []);
        Assert.That(result.Single().Quantity, Is.EqualTo(8));
    }

    [Test]
    public void Rejects_invalid_or_ineligible_facts()
    {
        var warehouse = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [(warehouse, -1, 0)], []));
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [(warehouse, 1, 0)],
            [(warehouse, Today.AddDays(-1), 2)]));
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [], [(warehouse, Today, 2)]));
    }

    [Test]
    public void Same_day_receipts_are_forecast_supply_and_duplicate_dates_are_grouped()
    {
        var warehouse = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(warehouse, 2.5m, 1)],
            [(warehouse, Today, 2), (warehouse, Today, 3)]);
        Assert.That(result.Single(), Is.EqualTo(new PromiseDate(Today, 6.5m)));
        Assert.That(AvailableToPromisePolicy.Calculate(Today, [], []).Single().Quantity, Is.Zero);
    }
}
