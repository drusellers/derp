using DERP.OrderToCash;
using DERP.Warehouse;

namespace DERP.Accounting.Tests;

public sealed class FreightProviderTests
{
    [TestCase("one-day", 1, 30)]
    [TestCase("two-day", 2, 20)]
    [TestCase("three-day", 3, 10)]
    public async Task Fixed_services_use_calendar_days_and_fixed_USD_prices(string id, int days, decimal amount)
    {
        var date = new DateOnly(2028, 2, 28);
        var result = await new SimulatedFreightProvider().Quote(new(Guid.NewGuid(), Guid.NewGuid(),
            new("Origin", "1 Example St", null, "Austin", "TX", "78701", "US"), "{}", id, date));
        Assert.Multiple(() =>
        {
            Assert.That(result.Service.Amount, Is.EqualTo(amount));
            Assert.That(result.Service.CalendarDays, Is.EqualTo(days));
            Assert.That(result.EstimatedDeliveryDate, Is.EqualTo(date.AddDays(days)));
            Assert.That(result.Currency, Is.EqualTo("USD"));
            Assert.That(result.Simulated, Is.True);
        });
    }
    [TestCase("2026-12-31", "2027-01-03")]
    [TestCase("2026-10-23", "2026-10-26")]
    public async Task Estimates_include_weekends_and_year_boundaries(string start, string end)
    {
        var result = await new SimulatedFreightProvider().Quote(new(Guid.NewGuid(), Guid.NewGuid(),
            new("Origin", "1 Example St", null, "Austin", "TX", "78701", "US"), "{}", "three-day", DateOnly.Parse(start)));
        Assert.That(result.EstimatedDeliveryDate, Is.EqualTo(DateOnly.Parse(end)));
    }
    [Test]
    public void Invalid_services_and_incomplete_origins_are_not_zero_cost_quotes()
    {
        Assert.Throws<ArgumentException>(() => SimulatedFreightProvider.Service("fedex"));
        var warehouse = new WarehouseFacility("Origin");
        Assert.That(FreightOptions.Ready(warehouse), Is.False);
        Assert.Throws<ArgumentException>(() => warehouse.SetAddress(new("Origin", "", null, "City", "Region", "123", "US")));
        warehouse.SetAddress(new(" Origin ", " 1 Example St ", null, "City", "Region", "123", "us"));
        Assert.That(warehouse.Address()!.CountryCode, Is.EqualTo("US"));
        Assert.That(warehouse.Address()!.Line1, Is.EqualTo("1 Example St"));
        warehouse.Deactivate();
        Assert.Throws<ArgumentException>(() => FreightOptions.Validate(warehouse, "three-day"));
        warehouse.SetAddress(null);
        Assert.That(warehouse.Address(), Is.Null);
    }
}
