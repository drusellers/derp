using System.Text.Json;
using DERP.OrderToCash;

namespace DERP.Accounting.Tests;

public sealed class ShipViaCatalogTests
{
    [TestCase("standard", "three-day", 10)]
    [TestCase("two-day", "two-day", 20)]
    [TestCase("next-day", "one-day", 30)]
    public void Starter_routes_to_cheapest_eligible_offering(string id, string service, decimal amount)
    {
        var route = ShipViaCatalog.Select(ShipViaCatalog.Defaults, FreightCatalog.Defaults, id);
        Assert.That(route.Service.Id, Is.EqualTo(service));
        Assert.That(route.Service.Amount, Is.EqualTo(amount));
        Assert.That(route.Candidates.All(s => s.CalendarDays <= route.Policy.MaximumCalendarDays), Is.True);
        ShipViaCatalog.ValidateSetup(ShipViaCatalog.Defaults, FreightCatalog.Defaults, "standard");
    }

    [Test]
    public void Routing_compares_carriers_and_excludes_inactive_unknown_transit_and_late_services()
    {
        IReadOnlyList<ShipViaPolicy> policies = [new("standard", "Standard", 3, ["slow", "unknown", "inactive", "express", "postal"])];
        IReadOnlyList<FreightCarrier> carriers = [
            new("a", "Express", [new("slow", "Slow", 4, 0), new("unknown", "Unknown", null, 0),
                new("inactive", "Inactive", 1, 0, false), new("express", "Express", 3, 10)]),
            new("b", "Postal", [new("postal", "Postal", 2, 8)])];
        var route = ShipViaCatalog.Select(policies, carriers, "standard");
        Assert.That(route.Service.CarrierId, Is.EqualTo("b"));
        Assert.That(route.Candidates.Select(s => s.Id), Is.EqualTo(new[] { "postal", "express" }));
        carriers = carriers.Select(c => c.Id == "b" ? c with { IsActive = false } : c).ToArray();
        Assert.That(ShipViaCatalog.Select(policies, carriers, "standard").Service.Id, Is.EqualTo("express"));
    }

    [Test]
    public void Price_then_speed_then_ordinal_ids_make_ties_deterministic()
    {
        IReadOnlyList<ShipViaPolicy> policies = [new("standard", "Standard", 3, ["z", "b", "a"])];
        IReadOnlyList<FreightCarrier> carriers = [new("z", "Z", [new("z", "Z", 3, 1)]),
            new("a", "A", [new("b", "B", 2, 1), new("a", "A", 2, 1)])];
        Assert.That(ShipViaCatalog.Select(policies, carriers, "standard").Service.Id, Is.EqualTo("a"));
        Assert.That(ShipViaCatalog.Select(policies, carriers.Reverse().ToArray(), "standard").Service.Id, Is.EqualTo("a"));
    }

    [Test]
    public void Invalid_unroutable_and_unknown_defaults_fail_without_inventing_a_route()
    {
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Parse("[]"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Parse("not-json"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Parse("[{\"id\":\"a\",\"name\":\"A\",\"allowedServiceIds\":[\"one-day\"]}]"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Validate([new("BAD", "Bad", 0, [])]));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Select([new("postal", "Postal", 3, ["first-class"])], FreightCatalog.Defaults, "postal"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.ValidateSetup(ShipViaCatalog.Defaults, FreightCatalog.Defaults, "missing"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.ValidateSetup([new("a", "A", 3, ["missing"])], FreightCatalog.Defaults, "a"));
        Assert.Throws<ArgumentException>(() => ShipViaCatalog.Select(ShipViaCatalog.Defaults, FreightCatalog.Defaults, "inactive"));
    }

    [Test]
    public void Receipt_retains_policy_snapshot_and_legacy_receipts_have_no_ship_via()
    {
        var route = ShipViaCatalog.Select(ShipViaCatalog.Defaults, FreightCatalog.Defaults, "standard");
        var json = JsonSerializer.Serialize(new { Input = new { ShipVia = route } });
        Assert.That(ShipViaCatalog.FromReceipt(json)!.Name, Is.EqualTo("Standard"));
        Assert.That(ShipViaCatalog.FromReceipt("{\"Input\":{\"ServiceId\":\"three-day\"}}"), Is.Null);
    }
}
