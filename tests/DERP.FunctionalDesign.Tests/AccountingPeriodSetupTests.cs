using DERP.Abstractions;
using DERP.GL;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    [Test]
    public async Task Period_interview_checks_live_setup_and_rejects_stale_review_without_mutating_calendar()
    {
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Period setup", "accounting-periods", 1, "Development"));
        await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("calendar", "calendar-months"), DesignDocumentTests.Answer("setup-year", "2028")]));
        var missing = await service.Preview(created.SessionId);
        Assert.That(missing.CanApply, Is.False);
        Assert.That(missing.Changes, Is.Empty);
        Assert.That(missing.Items.Single(i => i.QuestionId == "setup-year").ActionLink, Is.EqualTo("/finance/periods"));
        var periods = new GlPeriodOperations(source, TimeProvider.System, new Actor(), new Access());
        await periods.CreateYear(Guid.NewGuid(), 2028);
        var ready = await service.Preview(created.SessionId);
        Assert.That(ready.CanApply, Is.True);
        Assert.That(ready.References.Count(r => r.Kind == "accounting-period"), Is.EqualTo(12));
        Assert.That(ready.Changes, Is.Empty);
        var january = (await periods.List(2028))[0];
        await periods.Close(Guid.NewGuid(), january.Id, january.Version, "Setup review finished");
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(created.SessionId, ApplyRequest(ready)));
        var refreshed = await service.Preview(created.SessionId);
        Assert.That(refreshed.CanApply, Is.True, "Existence does not imply that every month must be open.");
        await service.Apply(created.SessionId, ApplyRequest(refreshed));
        Assert.That((await periods.List(2028))[0].Status, Is.EqualTo(AccountingPeriodStatus.Closed));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.That((await periods.History(2028)).Count, Is.EqualTo(2));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadAccountingPeriods").Preview(created.SessionId));
    }

    [TestCase("other-fiscal-year", "2028")]
    [TestCase("calendar-months", "0")]
    [TestCase("calendar-months", "10000")]
    [TestCase("calendar-months", "last year")]
    public async Task Unsupported_calendar_or_invalid_year_blocks_without_automatic_setup(string calendar, string year)
    {
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Period setup", "accounting-periods", 1, ""));
        await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("calendar", calendar), DesignDocumentTests.Answer("setup-year", year)]));
        var plan = await service.Preview(created.SessionId);
        Assert.That(plan.CanApply, Is.False);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(await Gl.AccountingPeriods.CountAsync(), Is.EqualTo(12), "Only fixture-created 2026 exists.");
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Apply(created.SessionId, ApplyRequest(plan)));
        var export = await service.Export(created.SessionId);
        Assert.That(DesignDocuments.ReadAnswers(export).Answers.Count, Is.EqualTo(2));
    }
}
