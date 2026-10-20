using DERP.Inventory;

namespace DERP.Stock.Tests;

public sealed class StockRequestTests
{
    private static StockRequest Receipt(decimal quantity = 1) =>
        new(Guid.NewGuid(), StockMovementKind.Receipt, Guid.NewGuid(), null, Guid.NewGuid(), quantity, new(2026, 10, 20), " receipt ");

    [Test]
    public void Canonical_request_trims_reason_and_preserves_exact_quantity()
    {
        Assert.That(Receipt(1.2345m).Canonical().Reason, Is.EqualTo("receipt"));
        Assert.That(Receipt(1.2345m).Canonical().Quantity, Is.EqualTo(1.2345m));
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("0.00001")]
    [TestCase("1000000000000000")]
    public void Invalid_receipt_quantities_are_rejected(string quantity) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Receipt(decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture)).Canonical());

    [Test]
    public void Adjustment_accepts_signed_delta_but_not_zero()
    {
        var request = Receipt(-2) with { Kind = StockMovementKind.Adjustment };
        Assert.That(request.Canonical().Quantity, Is.EqualTo(-2));
        Assert.Throws<ArgumentOutOfRangeException>(() => (request with { Quantity = 0 }).Canonical());
    }

    [Test]
    public void Invalid_shapes_and_required_fields_are_rejected()
    {
        var request = Receipt();
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => (request with { CommandId = Guid.Empty }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { ItemId = Guid.Empty }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { MovementDate = default }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { Reason = " " }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { Reason = new string('x', 201) }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { DestinationLocationId = Guid.Empty }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { SourceLocationId = Guid.NewGuid() }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { Kind = StockMovementKind.Transfer, SourceLocationId = request.DestinationLocationId }).Canonical());
            Assert.Throws<ArgumentException>(() => (request with { Kind = StockMovementKind.Issue }).Canonical());
            Assert.Throws<ArgumentOutOfRangeException>(() => (request with { Kind = (StockMovementKind)99 }).Canonical());
        });
    }

    [Test]
    public void Stocking_units_are_normalized_and_default_to_each()
    {
        Assert.That(new Item("Widget").StockingUnit, Is.EqualTo("EA"));
        Assert.That(new Item("Resin", stockingUnit: " kg ").StockingUnit, Is.EqualTo("KG"));
        Assert.That(new Item("R", "Resin", stockingUnit: " ft ").StockingUnit, Is.EqualTo("FT"));
        foreach (var unit in new[] { "", " ", "K G", "-KG", "Ä", new string('K', 11) })
            Assert.Throws<ArgumentException>(() => new Item("Resin", stockingUnit: unit));
        Assert.Throws<ArgumentNullException>(() => new Item("Resin", stockingUnit: null!));
    }

    [Test]
    public void Definition_drives_evaluation_and_mermaid_export()
    {
        var graph = StockOperations.PostingGraph;
        var evaluation = graph.Evaluate(id => id != "locations");
        Assert.Multiple(() =>
        {
            Assert.That(evaluation.Outcome, Is.EqualTo("blocked"));
            Assert.That(evaluation.Steps.Single(s => s.Id == "availability").State, Is.EqualTo(DERP.Abstractions.DecisionState.NotEvaluated));
            Assert.That(graph.ToMermaid(), Does.Contain("availability -->|Yes| posted"));
        });
    }
}
