using System.Text.Json;
using DERP.Abstractions.Scheduling;

namespace DERP.Planning;

public sealed record CheckShortagesParameters(Guid ItemId, Guid WarehouseId, int DateOffsetDays = 0);

/// <summary>Opt-in read-only advisory snapshot. Never refreshes proposals, buys, reserves or posts.</summary>
public sealed class CheckShortagesJob(PlanningOperations planning) : IScheduledJob
{
    public static IReadOnlyList<ScheduledJobContribution> Contributions { get; } = ScheduledJobs.Define(jobs =>
        jobs.Register<CheckShortagesJob>(new()
        {
            Key = "planning.check-shortages", Module = "ims.planning", Name = "Check planning shortages",
            Description = "Inspect one explicitly configured item/warehouse and record a bounded advisory shortage summary.",
            DefaultCron = "0 0 6 * * ?", AllowManualExecution = true, AllowsGlobalExecution = true,
            RequiredOperations = ["ReadPlanning", "ReadStock", "ReadSupplierItems", "ReadOrder", "ReadPurchaseOrder", "ReadVendor"],
            RequiredFeatures = ["planning-shortage-check"],
            ParameterType = typeof(CheckShortagesParameters),
            ValidateParameters = parameters => Validate(JobParameters.Read<CheckShortagesParameters>(parameters))
        }));

    public static void Validate(CheckShortagesParameters parameters)
    {
        if (parameters.ItemId == Guid.Empty || parameters.WarehouseId == Guid.Empty || parameters.DateOffsetDays is < -365 or > 365)
            throw new ArgumentException("Select an item, warehouse and date offset between -365 and 365 days.");
    }

    public static DateOnly PlanningDate(DateTimeOffset scheduledAt, string timeZone, int offset)
    {
        if (offset is < -365 or > 365) throw new ArgumentException("Date offset must be between -365 and 365 days.");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(scheduledAt, TimeZoneInfo.FindSystemTimeZoneById(timeZone)).DateTime)
            .AddDays(offset);
    }

    public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        var parameters = JobParameters.Read<CheckShortagesParameters>(context.Parameters);
        Validate(parameters);
        var date = PlanningDate(context.ScheduledAt, context.TimeZoneId, parameters.DateOffsetDays);
        var preview = await planning.PreviewShortages(parameters.ItemId, parameters.WarehouseId, date, cancellationToken);
        context.RecordResult(JsonSerializer.SerializeToElement(new
        {
            planningDate = date, isComplete = preview.IsComplete, totalShortage = preview.Calculation.TotalShortage,
            demandCount = preview.Calculation.Demand.Count, issueCount = preview.Issues.Count,
            policyVersion = preview.Calculation.PolicyVersion
        }));
    }
}
