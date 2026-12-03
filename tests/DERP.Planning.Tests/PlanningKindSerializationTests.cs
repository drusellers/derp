using System.Text.Json;

namespace DERP.Planning.Tests;

public sealed class PlanningKindSerializationTests
{
    [TestCase(PlanningSupplyKind.OnHand, "OnHand")]
    [TestCase(PlanningSupplyKind.PurchaseOrderLine, "PurchaseOrderLine")]
    [TestCase(PlanningSupplyKind.DraftPurchaseIntent, "DraftPurchaseIntent")]
    public void Supply_and_coverage_retain_existing_evidence_names(PlanningSupplyKind kind, string name)
    {
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        // Legacy evidence used a string Kind and the default serializer, not host-specific options.
        var legacy = JsonSerializer.Serialize(new
        {
            Kind = name, SourceId = id, SourceVersion = version, ScheduleVersion = (Guid?)null,
            AvailableDate = new DateOnly(2026, 10, 20), Quantity = 5m
        });
        var supply = JsonSerializer.Deserialize<PlanningSupply>(legacy)!;
        Assert.That(supply.Kind, Is.EqualTo(kind));
        Assert.That(JsonSerializer.Serialize(supply), Is.EqualTo(legacy));

        var coverage = new SupplyCoverage(kind, id, 3);
        var json = JsonSerializer.Serialize(coverage);
        Assert.That(JsonDocument.Parse(json).RootElement.GetProperty("Kind").GetString(), Is.EqualTo(name));
        Assert.That(JsonSerializer.Deserialize<SupplyCoverage>(json), Is.EqualTo(coverage));
    }

    [TestCase(UnassignedPlanningKind.Demand, "Demand")]
    [TestCase(UnassignedPlanningKind.Supply, "Supply")]
    public void Unassigned_kinds_retain_existing_api_names(UnassignedPlanningKind kind, string name)
    {
        Assert.That(JsonSerializer.Serialize(kind), Is.EqualTo($"\"{name}\""));
        Assert.That(JsonSerializer.Deserialize<UnassignedPlanningKind>($"\"{name}\""), Is.EqualTo(kind));
    }

    [Test]
    public void Unknown_supply_names_are_not_silently_accepted()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlanningSupplyKind>("\"Typo\""));
    }
}
