using System.Globalization;
using Quartz;
using Quartz.Spi;

namespace DERP.Scheduling.Tests;

public sealed class QuartzPolicyTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void Misfires_skip_or_coalesce_without_expanding_an_old_cron_backlog(bool fireOnce)
    {
        var before=DateTimeOffset.UtcNow;
        var trigger=(IOperableTrigger)TriggerBuilder.Create().StartAt(before.AddMinutes(-5))
            .WithCronSchedule("0/10 * * * * ?",cron=>
            {
                cron.InTimeZone(TimeZoneInfo.Utc);
                if (fireOnce) cron.WithMisfireHandlingInstructionFireAndProceed();
                else cron.WithMisfireHandlingInstructionDoNothing();
            }).Build();
        trigger.ComputeFirstFireTimeUtc(null);
        Assert.That(trigger.GetNextFireTimeUtc(),Is.LessThan(before));
        trigger.UpdateAfterMisfire(null);
        var after=DateTimeOffset.UtcNow;
        var next=trigger.GetNextFireTimeUtc();
        Assert.That(next,Is.GreaterThanOrEqualTo(before));
        if (fireOnce) Assert.That(next,Is.LessThanOrEqualTo(after));
        else Assert.That(next,Is.GreaterThan(after));
    }
    [TestCase("2026-03-07T00:00:00Z",23)]
    [TestCase("2026-10-31T00:00:00Z",25)]
    public void Daily_local_cron_preserves_wall_clock_across_DST_not_a_fixed_elapsed_interval(string start,int elapsedHours)
    {
        var zone=TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var expression=new CronExpression("0 0 6 * * ?") { TimeZone=zone };
        var first=expression.GetNextValidTimeAfter(DateTimeOffset.Parse(start,CultureInfo.InvariantCulture))!.Value;
        var second=expression.GetNextValidTimeAfter(first)!.Value;
        Assert.That(TimeZoneInfo.ConvertTime(first,zone).Hour,Is.EqualTo(6));
        Assert.That(TimeZoneInfo.ConvertTime(second,zone).Hour,Is.EqualTo(6));
        Assert.That((second-first).TotalHours,Is.EqualTo(elapsedHours));
    }
}
