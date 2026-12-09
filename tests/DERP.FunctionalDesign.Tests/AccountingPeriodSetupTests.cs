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
        var futureJanuary = (await periods.List(2028))[0];
        await periods.Open(Guid.NewGuid(), futureJanuary.Id, futureJanuary.Version, "Explicit setup opening");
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
        Assert.That((await periods.History(2028)).Count, Is.EqualTo(3));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadAccountingPeriods").Preview(created.SessionId));
    }

    [Test]
    public async Task Opening_year_questionnaire_v2_records_review_without_changing_periods_or_v1_interviews()
    {
        Assert.That(DesignCatalog.Get("accounting-periods", 1).Questions.Count, Is.EqualTo(2));
        var definition = DesignCatalog.Get("accounting-periods", 2);
        Assert.That(definition.Questions.Single(q => q.Id == "opening-period-review").Binding, Is.EqualTo("review-note"));
        var periods = new GlPeriodOperations(source, TimeProvider.System, new Actor(), new Access());
        var january = (await periods.List(2026))[0];
        await periods.Close(Guid.NewGuid(), january.Id, january.Version, "Opening year reviewed");
        var historyBefore = (await periods.History(2026)).Count;
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Opening fiscal year", "accounting-periods", 2, ""));
        var saved = await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("calendar", "calendar-months"), DesignDocumentTests.Answer("setup-year", "2026"),
                DesignDocumentTests.Answer("opening-period-review", "Reviewed actual opening months.")]));
        Assert.That((await service.Preview(created.SessionId)).CanApply, Is.False);
        await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), saved.Version,
            [DesignDocumentTests.Answer("calendar", "calendar-months"), DesignDocumentTests.Answer("setup-year", "2026"),
                DesignDocumentTests.Answer("opening-period-review", "Reviewed actual opening months.", true, "Confirmed in Finance; no automated calendar changes.")]));
        var plan = await service.Preview(created.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        var export = DesignDocuments.ReadAnswers(await service.Export(created.SessionId));
        Assert.That(export.Answers.Count, Is.EqualTo(3));
        await service.Apply(created.SessionId, ApplyRequest(plan));
        Assert.That((await periods.List(2026))[0].Status, Is.EqualTo(AccountingPeriodStatus.Closed));
        Assert.That((await periods.History(2026)).Count, Is.EqualTo(historyBefore));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Books_questionnaire_v3_checks_real_ownership_and_preserves_historical_versions()
    {
        Assert.That(DesignCatalog.Get("accounting-periods", 1).Questions.Count, Is.EqualTo(2));
        Assert.That(DesignCatalog.Get("accounting-periods", 2).Questions.Count, Is.EqualTo(3));
        var service = Service();
        var created = await service.Create(new(Guid.NewGuid(), Guid.NewGuid(), "Books review", "accounting-periods", 3, ""));
        await service.SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("financial-books", true), DesignDocumentTests.Answer("functional-currency", "usd"),
                DesignDocumentTests.Answer("accounting-basis", "accrual"), DesignDocumentTests.Answer("calendar", "calendar-months"),
                DesignDocumentTests.Answer("setup-year", "2026"),
                DesignDocumentTests.Answer("opening-period-review", "Reviewed opening months.", true, "Confirmed actual ledger setup.")]));
        var plan = await service.Preview(created.SessionId);
        Assert.That(plan.CanApply, Is.True);
        Assert.That(plan.Changes, Is.Empty);
        Assert.That(plan.References.Count(r => r.Kind.StartsWith("financial-", StringComparison.Ordinal)), Is.EqualTo(4));
        await service.Apply(created.SessionId, ApplyRequest(plan));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadLedger").Preview(created.SessionId));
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
