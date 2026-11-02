using DERP.OrderToCash;

namespace DERP.Accounting.Tests;

public sealed class FreightCatalogTests
{
    [Test]
    public async Task Defaults_have_two_carriers_and_postal_has_no_promised_arrival()
    {
        Assert.That(FreightCatalog.Defaults.Select(c => c.Name), Is.EqualTo(new[] { "Demo Express", "Demo Postal" }));
        var postal = FreightCatalog.Service(FreightCatalog.Defaults, "first-class", "demo-postal");
        var result = await new SimulatedFreightProvider().Quote(new(Guid.NewGuid(), Guid.NewGuid(),
            new("Origin", "1 Example St", null, "Austin", "TX", "78701", "US"), "{}", postal.Id, new(2026, 1, 1), postal));
        Assert.That(result.Service.Amount, Is.EqualTo(5));
        Assert.That(result.Service.CalendarDays, Is.Null);
        Assert.That(result.EstimatedDeliveryDate, Is.Null);
        Assert.That(result.Service.CarrierId, Is.EqualTo("demo-postal"));
        Assert.That(FreightCatalog.Parse(System.Text.Json.JsonSerializer.Serialize(FreightCatalog.Defaults, FreightCatalog.Json)).Count, Is.EqualTo(2));
    }

    [Test]
    public void Inactive_carriers_levels_and_cross_carrier_selections_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => FreightCatalog.Service(FreightCatalog.Defaults, "first-class", "demo-express"));
        var carriers = FreightCatalog.Defaults.Select(c => c.Id == "demo-postal" ? c with { IsActive = false } : c).ToArray();
        Assert.Throws<ArgumentException>(() => FreightCatalog.Service(carriers, "first-class"));
        var levels = FreightCatalog.Defaults.Select(c => c with { Levels = c.Levels.Select(l => l.Id == "one-day" ? l with { IsActive = false } : l).ToArray() }).ToArray();
        Assert.Throws<ArgumentException>(() => FreightCatalog.Service(levels, "one-day"));
    }

    [TestCase(-1, 3)]
    [TestCase(1.001, 3)]
    [TestCase(5, 0)]
    [TestCase(5, 366)]
    public void Bad_charges_and_estimates_are_rejected(decimal amount, int days) =>
        Assert.Throws<ArgumentException>(() => FreightCatalog.Validate([new("carrier", "Carrier", [new("level", "Level", days, amount)])]));

    [Test]
    public void Duplicate_ids_and_no_active_offerings_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => FreightCatalog.Validate([]));
        Assert.Throws<ArgumentException>(() => FreightCatalog.Validate([new("a", "A", [new("level", "One", 1, 1)]), new("b", "B", [new("level", "Two", 2, 2)])]));
        Assert.Throws<ArgumentException>(() => FreightCatalog.Validate([new("a", "A", [new("one", "One", 1, 1, false)])]));
        Assert.Throws<ArgumentException>(() => FreightCatalog.Parse("not-json"));
        Assert.Throws<ArgumentException>(() => FreightCatalog.Parse("[]"));
    }
}
