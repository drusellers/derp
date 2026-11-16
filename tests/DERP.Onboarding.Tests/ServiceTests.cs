using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Onboarding.Tests;

public sealed partial class ServiceTests
{
    private NpgsqlConnection admin = null!;
    private NpgsqlDataSource source = null!;
    private string database = "";
    private Guid company;
    private sealed class Actor : ICurrentActor { public string ActorId => "onboarding-test"; }
    private sealed class Access(Guid allowed, string? denied = null) : IOnboardingCompanyAuthorizer, IOperationAuthorizer
    {
        public Task<bool> IsAllowed(Guid id, string operation, string? moduleId, CancellationToken ct = default) => Task.FromResult(id == allowed && operation != denied && operation + ":" + moduleId != denied);
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
    private OnboardingService Service(string? denied = null, bool empty = false)
    {
        var access = new Access(company, denied);
        return new(source, TimeProvider.System, new Actor(), access, access,
            new OnboardingCatalog(empty ? [] : [
                new CatalogTests.Contributor("GL", CatalogTests.Item("gl.chart") with { Required = true },
                    CatalogTests.Item("gl.policy", "gl.chart") with { Kind = OnboardingItemKind.Decision, Required = true }),
                new CatalogTests.Contributor("INV", CatalogTests.Item("inv.lots"))]), [], [], []);
    }
    [SetUp]
    public async Task Setup()
    {
        company = Guid.NewGuid();
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        admin = new(settings.ConnectionString); await admin.OpenAsync(); database = "derp_onboarding_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin)) await create.ExecuteNonQueryAsync();
        settings.Database = database; source = NpgsqlDataSource.Create(settings.ConnectionString);
        await using var db = new OnboardingDbContext(ModuleContexts.Options<OnboardingDbContext>(OnboardingDbContext.Schema, settings.ConnectionString));
        await db.Database.MigrateAsync();
    }
    [TearDown]
    public async Task Cleanup()
    {
        await source.DisposeAsync(); NpgsqlConnection.ClearAllPools();
        await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync(); await admin.DisposeAsync();
    }
    private Task<OnboardingResult> Start() => Service().Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
    private static JsonElement Text(string text) => JsonSerializer.SerializeToElement(text);
    [Test]
    public async Task Discovery_promotion_and_verification_preserve_history_and_dependencies()
    {
        var service = Service(); var started = await Start(); var id = started.OnboardingId;
        var items = (await service.Items(company, id)).Rows;
        var chart = items.Single(i => i.Definition.Id == "gl.chart");
        var policy = items.Single(i => i.Definition.Id == "gl.policy");
        Assert.That((await service.Progress(company, id)).Blocked, Is.EqualTo(1));
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Verify(company, id, policy.Id, new(Guid.NewGuid(), started.Version, "Reviewed")));
        var noteRequest = new RecordOnboardingEntry(Guid.NewGuid(), started.Version, "INV", null, OnboardingEntryType.Note, Text("Needs lot tracking"), SourceModuleId: "GL");
        var recorder = new DERP.GL.GeneralLedgerDiscoveryRecorder(service);
        var note = await recorder.Record(company, id, noteRequest.CommandId, noteRequest.ExpectedVersion, "Needs lot tracking", "INV");
        Assert.That(OnboardingCatalog.Serialize(await service.Record(company, id, noteRequest)), Is.EqualTo(OnboardingCatalog.Serialize(note)));
        var promoted = await service.Promote(company, id, new(Guid.NewGuid(), note.Version, note.CreatedId!.Value, "INV", "INV.setup", "Configure lots", OnboardingItemKind.Task, false, "Discovery review"));
        Assert.ThrowsAsync<InvalidOperationException>(() => service.Promote(company, id, new(Guid.NewGuid(), promoted.Version, note.CreatedId!.Value, "INV", "INV.setup", "Again", OnboardingItemKind.Task, false, "Review")));
        var verified = await service.Verify(company, id, chart.Id, new(Guid.NewGuid(), promoted.Version, "Chart reviewed"));
        var answer = await service.Record(company, id, new(Guid.NewGuid(), verified.Version, "GL", policy.Id, OnboardingEntryType.Decision, Text("Recognize at delivery"), OnboardingStage.Decision));
        var done = await service.Verify(company, id, policy.Id, new(Guid.NewGuid(), answer.Version, "Policy reviewed"));
        Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeItem(company, id, chart.Id, new(Guid.NewGuid(), done.Version, "Reopen", OnboardingItemStatus.InProgress)));
        Assert.That((await service.Progress(company, id)).CanComplete, Is.True);
        var completed = await service.Complete(company, id, new(Guid.NewGuid(), done.Version, "Required setup verified"));
        Assert.That(completed.Status, Is.EqualTo(OnboardingStatus.Completed));
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Record(company, id, noteRequest with { CommandId = Guid.NewGuid(), ExpectedVersion = completed.Version }));
        var history = await service.History(company, id);
        Assert.That(history.Rows.Any(e => e.Id == note.CreatedId && e.ItemId == null && e.AuthorId == "onboarding-test"), Is.True);
        Assert.That((await Service(empty: true).Detail(company, id)).Sections, Has.Count.EqualTo(2));
    }
    [Test]
    public async Task Permissions_scope_stale_versions_and_unknown_references_fail_closed()
    {
        var started = await Start(); var id = started.OnboardingId;
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service().Detail(Guid.NewGuid(), id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("Read").Progress(company, id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("Record").Record(company, id, new(Guid.NewGuid(), started.Version, "GL", null, OnboardingEntryType.Note, Text("Denied"))));
        Assert.ThrowsAsync<InvalidOperationException>(() => Start());
        var item = (await Service().Items(company, id)).Rows[0];
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Service().Verify(company, id, item.Id, new(Guid.NewGuid(), Guid.NewGuid(), "Stale")));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Record(company, id, new(Guid.NewGuid(), started.Version, "GL", Guid.NewGuid(), OnboardingEntryType.Note, Text("Foreign item"))));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().Link(company, id, item.Id, new(Guid.NewGuid(), started.Version, "Link", new("GL", "account", Guid.NewGuid()))));
        Assert.That((await Service().Detail(company, id)).Onboarding.Version, Is.EqualTo(started.Version));
    }
    [Test]
    public async Task Required_items_cannot_skip_and_optional_skips_do_not_inflate_progress()
    {
        var started = await Start(); var items = (await Service().Items(company, started.OnboardingId)).Rows;
        var required = items.First(i => i.Definition.Required); var optional = items.Single(i => !i.Definition.Required);
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().ChangeItem(company, started.OnboardingId, required.Id, new(Guid.NewGuid(), started.Version, "Skip", OnboardingItemStatus.Skipped)));
        await Service().ChangeItem(company, started.OnboardingId, optional.Id, new(Guid.NewGuid(), started.Version, "Not needed", OnboardingItemStatus.Skipped));
        var progress = await Service().Progress(company, started.OnboardingId);
        Assert.That(progress.Skipped, Is.EqualTo(1)); Assert.That(progress.RequiredCompleted, Is.Zero); Assert.That(progress.CanComplete, Is.False);
    }
    [Test]
    public async Task Concurrent_starts_have_one_winner_and_identical_command_retries_are_safe()
    {
        var command = new StartOnboarding(Guid.NewGuid(), Guid.NewGuid());
        var results = await Task.WhenAll(Service().Start(company, command), Service().Start(company, command));
        Assert.That(OnboardingCatalog.Serialize(results[0]), Is.EqualTo(OnboardingCatalog.Serialize(results[1])));
        Assert.That((await Service().List(company)).Rows, Has.Count.EqualTo(1));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("Start").Start(company, command));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("Read:GL").Start(company, command));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().Start(company, command with { OnboardingId = Guid.NewGuid() }));
    }
}
