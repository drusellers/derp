namespace DERP.Planning.Tests;

public sealed class AvailableToPromisePolicyTests
{
    private static readonly DateOnly Today = new(2026, 10, 30);

    [Test]
    public void Protects_all_demand_and_nets_partial_receipts_by_date()
    {
        var location = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(location, 10, 15)],
            [(location, Today.AddDays(2), 3), (location, Today.AddDays(4), 8)]);
        Assert.That(result.Select(r => r.Quantity), Is.EqualTo(new[] { 0m, 0m, 6m }));
        Assert.That(result.Select(r => r.Date), Is.Ordered);
    }

    [Test]
    public void Does_not_offset_one_locations_demand_with_another_locations_stock()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(a, 10, 15), (b, 8, 0)], []);
        Assert.That(result.Single().Quantity, Is.EqualTo(8));
    }

    [Test]
    public void Rejects_invalid_or_ineligible_facts()
    {
        var location = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [(location, -1, 0)], []));
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [(location, 1, 0)],
            [(location, Today.AddDays(-1), 2)]));
        Assert.Throws<ArgumentException>(() => AvailableToPromisePolicy.Calculate(Today, [], [(location, Today, 2)]));
    }

    [Test]
    public void Same_day_receipts_are_forecast_supply_and_duplicate_dates_are_grouped()
    {
        var location = Guid.NewGuid();
        var result = AvailableToPromisePolicy.Calculate(Today, [(location, 2.5m, 1)],
            [(location, Today, 2), (location, Today, 3)]);
        Assert.That(result.Single(), Is.EqualTo(new PromiseDate(Today, 6.5m)));
        Assert.That(AvailableToPromisePolicy.Calculate(Today, [], []).Single().Quantity, Is.Zero);
    }
}
