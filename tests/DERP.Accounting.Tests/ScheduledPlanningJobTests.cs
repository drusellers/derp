using System.Text.Json;
using DERP.Abstractions.Scheduling;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Scheduled_shortage_check_is_authorized_and_advisory_without_business_writes()
    {
        await Demand(15);
        var purchaseCount = await Po.PurchaseOrders.CountAsync();
        var historyCount = await Po.Operations.CountAsync();
        var journals = await Gl.JournalEntries.CountAsync();
        var proposals = await Planning.Proposals.CountAsync();
        var context = new JobExecutionContext
        {
            ExecutionId = Guid.NewGuid(), ScheduleId = new(Guid.NewGuid()), JobKey = "planning.check-shortages",
            RuntimeInstanceId = "scheduler-test", RequestedBy = "admin", TriggerType = JobTriggerType.Manual,
            ScheduledAt = new DateTimeOffset(Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), TimeZoneId = "UTC",
            CompanyId = null, Parameters = JsonSerializer.SerializeToElement(new CheckShortagesParameters(item.Id, warehouse.Id), JobParameters.Json)
        };
        await new CheckShortagesJob(Planner()).ExecuteAsync(context, default);
        Assert.That(context.Result, Is.Not.Null);
        Assert.That(context.Result!.Value.GetProperty("planningDate").GetString(), Is.EqualTo(Date.ToString("yyyy-MM-dd")));
        Assert.That(await Po.PurchaseOrders.CountAsync(), Is.EqualTo(purchaseCount));
        Assert.That(await Po.Operations.CountAsync(), Is.EqualTo(historyCount));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(journals));
        Assert.That(await Planning.Proposals.CountAsync(), Is.EqualTo(proposals));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new CheckShortagesJob(Planner(new Deny("ReadPlanning"))).ExecuteAsync(context, default));
    }
}
