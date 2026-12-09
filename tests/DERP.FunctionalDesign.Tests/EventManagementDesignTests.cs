using DERP.Abstractions;
using DERP.EventManagement;
using Microsoft.EntityFrameworkCore;

namespace DERP.FunctionalDesign.Tests;

public sealed partial class FunctionalDesignOperationsTests
{
    private static DesignAnswer WorkerBounds(int concurrency = 4) => DesignDocumentTests.Answer("execution-bounds", new[]
    { new EventWorkerBounds(concurrency, 1000, 300, 2000, 900000) });
    [Test]
    public async Task Event_worker_review_is_read_only_fail_closed_and_stales_on_effective_policy_changes()
    {
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Event worker review", "event-management", 1, "Development"));
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("consume-events", true), DesignDocumentTests.Answer("hosting", "worker"), DesignDocumentTests.Answer("service-identity", "events-worker"),
                WorkerBounds(), DesignDocumentTests.Answer("consumers", "stock-planning")]));
        var blocked = await Service().Preview(created.SessionId); Assert.That(blocked.CanApply, Is.False); Assert.That(blocked.Changes, Is.Empty);
        await Set("DERP_EVENTS_WORKER_OPERATIONS", "events.workers.run,RecordProposalStockChange");
        var ready = await Service().Preview(created.SessionId); Assert.That(ready.CanApply, Is.True); Assert.That(ready.Changes, Is.Empty);
        Assert.That(ready.Items.All(i => i.State is "completed" or "optional"), Is.True);
        var export = await Service().Export(created.SessionId);
        var imported = DesignDocuments.ReadAnswers(export); Assert.That(imported.Header.DefinitionId, Is.EqualTo("event-management"));
        await Set("Events:Worker:Concurrency", "5", "Development");
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(created.SessionId, ApplyRequest(ready)));
        var current = await Service().Detail(created.SessionId);
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), current.Session.Version, [WorkerBounds(5)]));
        var fresh = await Service().Preview(created.SessionId); Assert.That(fresh.CanApply, Is.True); await Service().Apply(created.SessionId, ApplyRequest(fresh));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(2), "Reviewed checks never write runtime settings/grants.");
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("ReadConfiguration").Preview(created.SessionId));
    }
    [Test]
    public async Task Event_worker_explicit_disabled_decision_does_not_clear_retained_answers_or_activate_processes()
    {
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Disabled events", "event-management", 1, ""));
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("consume-events", false), DesignDocumentTests.Answer("hosting", "web"), WorkerBounds(999)]));
        var plan = await Service().Preview(created.SessionId); Assert.That(plan.CanApply, Is.True); Assert.That(plan.Changes, Is.Empty);
        Assert.That(plan.Items.Where(i => i.QuestionId is "hosting" or "execution-bounds").All(i => i.State == "inactive"), Is.True);
        await Service().Apply(created.SessionId, ApplyRequest(plan)); Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.Zero);
    }
    [Test]
    public async Task Event_worker_unsupported_consumers_and_invalid_bounds_are_blocked_not_installed_or_coerced()
    {
        await Set("DERP_EVENTS_WORKER_OPERATIONS", "events.workers.run,RecordProposalStockChange");
        var created = await Service().Create(new(Guid.NewGuid(), Guid.NewGuid(), "Unsupported events", "event-management", 1, ""));
        await Service().SaveAnswers(created.SessionId, new(Guid.NewGuid(), created.Version,
            [DesignDocumentTests.Answer("consume-events", true), DesignDocumentTests.Answer("hosting", "worker"), DesignDocumentTests.Answer("service-identity", "events-worker"),
                WorkerBounds(100), DesignDocumentTests.Answer("consumers", "external-webhooks")]));
        var plan = await Service().Preview(created.SessionId); Assert.That(plan.CanApply, Is.False); Assert.That(plan.Changes, Is.Empty);
        Assert.That(plan.Items.Where(i => i.QuestionId is "execution-bounds" or "consumers").All(i => i.State == "blocked"), Is.True);
        Assert.ThrowsAsync<OperationBlockedException>(() => Service().Apply(created.SessionId, ApplyRequest(plan)));
        Assert.That(await Config.ConfigurationEntries.CountAsync(), Is.EqualTo(1));
    }
}
