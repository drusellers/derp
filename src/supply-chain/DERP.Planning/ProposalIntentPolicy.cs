namespace DERP.Planning;

internal sealed record DraftIntent(Guid OrderId, Guid LineId, Guid OrderVersion, decimal Quantity,
    Guid? WarehouseId, DateOnly? ExpectedDate, Guid? ScheduleVersion, IReadOnlyList<Guid> Origins);

internal static class ProposalIntentPolicy
{
    internal static ProposalPlan Calculate(ShortagePreview snapshot, IReadOnlyList<DraftIntent> drafts)
    {
        var supply = snapshot.Supply.ToList();
        var issues = snapshot.Issues.ToList();
        foreach (var line in drafts)
        {
            if (line.WarehouseId != snapshot.WarehouseId)
            {
                if (line.Origins.Contains(snapshot.WarehouseId)) issues.Add(new("UnresolvedDraftIntent", line.OrderId, line.LineId, line.Quantity,
                    "Converted draft intent is moved or unscheduled; review it before recommending more purchases."));
                continue;
            }
            if (line.ExpectedDate < snapshot.PlanningDate)
            {
                issues.Add(new("UnresolvedDraftIntent", line.OrderId, line.LineId, line.Quantity,
                    "Converted draft intent is overdue; review it before recommending more purchases."));
                continue;
            }
            supply.Add(new(PlanningSupplyKind.DraftPurchaseIntent, line.LineId, line.OrderVersion, line.ScheduleVersion, line.ExpectedDate!.Value, line.Quantity));
        }
        snapshot = snapshot with { Issues = issues };
        var calculation = ShortagePolicy.Calculate(snapshot.PlanningDate, snapshot.Calculation.Demand.Select(d => d.Demand).ToArray(), supply, snapshot.Suppliers);
        var exceptions = calculation.UnusedSupply.Where(u => u.Remaining > 0 && u.Supply.Kind != PlanningSupplyKind.OnHand)
            .Select(u => new ProposalException("ExcessBuyingIntent", u.Supply.SourceId, u.Remaining,
                "Incoming PO or pending draft intent exceeds current demand coverage. Buyer review required; no PO was changed.")).ToArray();
        return new(snapshot, calculation, exceptions);
    }
}
