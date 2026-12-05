namespace DERP.Planning;

public sealed record PlanningDemand(Guid OrderId, Guid LineId, Guid OrderVersion, Guid ScheduleVersion,
    DateOnly NeedDate, decimal Quantity);
public sealed record PlanningSupply(PlanningSupplyKind Kind, Guid SourceId, Guid SourceVersion, Guid? ScheduleVersion,
    DateOnly AvailableDate, decimal Quantity);
public sealed record SupplierLeadTime(Guid VendorId, Guid Version, int CalendarDays, Guid? VendorVersion = null,
    decimal UnitPrice = 0, string VendorItemNumber = "", bool IsPreferred = false);
public sealed record SupplyCoverage(PlanningSupplyKind Kind, Guid SourceId, decimal Quantity);
public sealed record PurchaseTiming(Guid VendorId, DateOnly OrderBy, bool ExpediteRequired);
public sealed record DemandCoverage(PlanningDemand Demand, DateOnly EffectiveNeedDate, decimal Covered, decimal Shortage,
    IReadOnlyList<SupplyCoverage> Sources, IReadOnlyList<PurchaseTiming> Purchasing);
public sealed record UnusedSupply(PlanningSupply Supply, decimal Remaining);
public sealed record ShortageCalculation(int PolicyVersion, IReadOnlyList<DemandCoverage> Demand,
    IReadOnlyList<UnusedSupply> UnusedSupply)
{
    public decimal TotalShortage => Demand.Sum(d => d.Shortage);
}

/// <summary>
/// Pure pooled, first-need-date netting. An uncovered quantity assumes a hypothetical on-time
/// replenishment, not consumption of later real supply. It creates no reservations or proposals.
/// </summary>
public static class ShortagePolicy
{
    public const int Version = 1;

    public static ShortageCalculation Calculate(DateOnly planningDate, IReadOnlyList<PlanningDemand> demand,
        IReadOnlyList<PlanningSupply> supply, IReadOnlyList<SupplierLeadTime> suppliers)
    {
        if (planningDate == default) throw new ArgumentException("A planning date is required.");
        if (demand.Any(d => d.Quantity <= 0 || d.NeedDate == default || d.LineId == Guid.Empty)
            || demand.Select(d => d.LineId).Distinct().Count() != demand.Count
            || supply.Any(s => !Enum.IsDefined(s.Kind) || s.Quantity < 0 || s.AvailableDate == default)
            || supply.Select(s => (s.Kind, s.SourceId)).Distinct().Count() != supply.Count
            || suppliers.Any(s => s.CalendarDays < 0 || s.CalendarDays > 3650))
            throw new ArgumentException("Invalid or duplicate planning facts.");
        var orderedSupply = supply.OrderBy(s => s.AvailableDate).ThenBy(s => s.Kind.ToString(), StringComparer.Ordinal).ThenBy(s => s.SourceId).ToArray();
        var remaining = orderedSupply.Select(s => s.Quantity).ToArray();
        var results = new List<DemandCoverage>();
        foreach (var row in demand.OrderBy(d => d.NeedDate).ThenBy(d => d.OrderId).ThenBy(d => d.LineId))
        {
            var needDate = row.NeedDate < planningDate ? planningDate : row.NeedDate;
            var needed = row.Quantity;
            var coverage = new List<SupplyCoverage>();
            for (var i = 0; i < orderedSupply.Length && needed > 0; i++)
            {
                if (orderedSupply[i].AvailableDate > needDate || remaining[i] == 0) continue;
                var quantity = Math.Min(needed, remaining[i]);
                coverage.Add(new(orderedSupply[i].Kind, orderedSupply[i].SourceId, quantity));
                remaining[i] -= quantity; needed -= quantity;
            }
            var timings = needed == 0 ? [] : suppliers.OrderBy(s => s.CalendarDays).ThenBy(s => s.VendorId)
                .Select(s =>
                {
                    // Saturate at DateOnly.MinValue instead of underflowing extreme input dates.
                    var orderBy = DateOnly.FromDayNumber(Math.Max(0, needDate.DayNumber - s.CalendarDays));
                    return new PurchaseTiming(s.VendorId, orderBy, orderBy < planningDate);
                }).ToArray();
            results.Add(new(row, needDate, row.Quantity - needed, needed, coverage, timings));
        }
        return new(Version, results, orderedSupply.Select((s, i) => new UnusedSupply(s, remaining[i])).ToArray());
    }
}
