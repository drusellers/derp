using DERP.Planning;

namespace DERP.Planning.Tests;

public sealed class ScheduledShortageCheckTests
{
    [Test]
    public void Planning_date_uses_scheduled_occurrence_and_zone_not_execution_wall_clock()
    {
        var occurrence = new DateTimeOffset(2026, 3, 8, 5, 30, 0, TimeSpan.Zero);
        Assert.That(CheckShortagesJob.PlanningDate(occurrence, "America/Chicago", 0), Is.EqualTo(new DateOnly(2026, 3, 7)));
        Assert.That(CheckShortagesJob.PlanningDate(occurrence, "UTC", 0), Is.EqualTo(new DateOnly(2026, 3, 8)));
        Assert.That(CheckShortagesJob.PlanningDate(occurrence, "America/Chicago", 1), Is.EqualTo(new DateOnly(2026, 3, 8)));
        Assert.Throws<ArgumentException>(() => CheckShortagesJob.Validate(new(Guid.Empty, Guid.NewGuid())));
        Assert.Throws<ArgumentException>(() => CheckShortagesJob.Validate(new(Guid.NewGuid(), Guid.NewGuid(), 366)));
    }
}
