using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Inventory_characterization_keeps_real_shortage_distinct_from_linked_draft_intent_without_writes()
    {
        var proposal = (await Recommend(12)).Single();
        await Proposals().Convert(Conversion(proposal, 5));
        var receipts = await Planning.Operations.CountAsync();
        var real = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        var buying = await Proposals().Preview(item.Id, warehouse.Id, Date);
        Assert.Multiple(() =>
        {
            Assert.That(real.Calculation.TotalShortage, Is.EqualTo(12));
            Assert.That(buying.Snapshot.Calculation.TotalShortage, Is.EqualTo(12));
            Assert.That(buying.Calculation.TotalShortage, Is.EqualTo(7));
            Assert.That(buying.Calculation.UnusedSupply.Single(s => s.Supply.Kind == PlanningSupplyKind.DraftPurchaseIntent).Supply.Quantity, Is.EqualTo(5));
            Assert.That(real.IsComplete, Is.True);
        });
        Assert.That(await Planning.Operations.CountAsync(), Is.EqualTo(receipts));
    }

    [Test]
    public async Task Inventory_characterization_unscheduled_demand_is_item_wide_incomplete_not_zero_demand()
    {
        await Demand(9, schedule: false);
        var preview = await Planner().PreviewShortages(item.Id, warehouse.Id, Date);
        Assert.That(preview.IsComplete, Is.False);
        Assert.That(preview.Issues.Single(i => i.Code == "UnscheduledDemand").Quantity, Is.EqualTo(9));
        Assert.That(preview.Calculation.Demand, Is.Empty);
        Assert.That((await Proposals().Preview(item.Id, warehouse.Id, Date)).Snapshot.IsComplete, Is.False);
    }
}
