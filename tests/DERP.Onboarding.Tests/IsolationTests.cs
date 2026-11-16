using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Onboarding.Tests;

public sealed partial class ServiceTests
{
    private sealed class Binding(Guid id) : IOnboardingDatabaseBinding { public Guid CompanyId => id; }
    private sealed class Files(Guid company) : IOnboardingAttachmentStorage
    {
        public Task<bool> Owns(Guid companyId, Guid entryId, OnboardingFile file, CancellationToken ct = default) =>
            Task.FromResult(companyId == company && file.ObjectKey == "trusted/object");
    }
    private sealed class References(Guid company) : IOnboardingReferenceValidator
    {
        public string ModuleId => "GL"; public string Kind => "account";
        public Guid Version { get; set; } = Guid.NewGuid();
        public Task<OnboardingReference> Validate(Guid companyId, OnboardingReference reference, CancellationToken ct = default)
        {
            if (companyId != company) throw new UnauthorizedAccessException();
            return Task.FromResult(reference with { Label = "Trusted account", Version = Version });
        }
    }
    private OnboardingService Custom(Guid allowedCompany, IOnboardingDatabaseBinding[]? binding = null,
        IOnboardingAttachmentStorage[]? files = null, IOnboardingReferenceValidator[]? references = null, bool requiredReference = false)
    {
        var access = new Access(allowedCompany);
        return new(source, TimeProvider.System, new Actor(), access, access,
            new OnboardingCatalog([new CatalogTests.Contributor("GL", CatalogTests.Item("gl.setup") with { RequiresReference = requiredReference })]),
            references ?? [], files ?? [], binding ?? []);
    }
    private OnboardingDbContext Database() => new(new DbContextOptionsBuilder<OnboardingDbContext>().UseNpgsql(source, pg => pg.UseParadeDb()).Options);

    [Test]
    public async Task Company_item_entry_and_attachment_references_cannot_cross_boundaries()
    {
        var first = await Custom(company).Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var otherCompany = Guid.NewGuid(); var otherService = Custom(otherCompany);
        var second = await otherService.Start(otherCompany, new(Guid.NewGuid(), Guid.NewGuid()));
        var otherItem = (await otherService.Items(otherCompany, second.OnboardingId)).Rows.Single();
        var foreign = await otherService.Record(otherCompany, second.OnboardingId, new(Guid.NewGuid(), second.Version, "GL", otherItem.Id, OnboardingEntryType.Decision, Text("Other company policy")));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Custom(company).Record(company, first.OnboardingId,
            new(Guid.NewGuid(), first.Version, "GL", otherItem.Id, OnboardingEntryType.Note, Text("Foreign"))));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Custom(company).Record(company, first.OnboardingId,
            new(Guid.NewGuid(), first.Version, "GL", null, OnboardingEntryType.Decision, Text("Foreign supersession"), SupersedesEntryId: foreign.CreatedId)));
        Assert.ThrowsAsync<KeyNotFoundException>(() => Custom(company).RegisterAttachment(company, first.OnboardingId,
            new(Guid.NewGuid(), first.Version, foreign.CreatedId!.Value, new("object", "file.pdf", "application/pdf"))));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Custom(otherCompany).History(company, first.OnboardingId));
        await using var db = Database();
        var error = Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO onboarding.onboarding_item_dependency (company_id,onboarding_id,item_id,depends_on_item_id)
            VALUES ({company},{first.OnboardingId},{otherItem.Id},{Guid.NewGuid()})
            """));
        Assert.That(error!.SqlState, Is.EqualTo("23503"));
    }

    [Test]
    public async Task Supersession_retains_decisions_and_only_latest_content_drives_verification()
    {
        var started = await Start(); var id = started.OnboardingId;
        var items = (await Service().Items(company, id)).Rows; var policy = items.Single(i => i.Definition.Id == "gl.policy");
        var original = await Service().Record(company, id, new(Guid.NewGuid(), started.Version, "GL", policy.Id,
            OnboardingEntryType.Decision, Text("Original decision")));
        var corrected = await Service().Record(company, id, new(Guid.NewGuid(), original.Version, "GL", policy.Id,
            OnboardingEntryType.Decision, Text("Revised decision and rationale"), SupersedesEntryId: original.CreatedId));
        Assert.That((await Service().History(company, id, policy.Id)).Rows.Count(e => e.EntryType == OnboardingEntryType.Decision), Is.EqualTo(2));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service().Record(company, id, new(Guid.NewGuid(), corrected.Version, "GL", policy.Id,
            OnboardingEntryType.Decision, Text("Fork"), SupersedesEntryId: original.CreatedId)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service("Record:GL").Record(company, id, new(Guid.NewGuid(), corrected.Version, "GL", null,
            OnboardingEntryType.Note, Text("Denied module"))));
    }

    [Test]
    public async Task Storage_attestation_is_required_and_attachment_metadata_is_retained()
    {
        var service = Custom(company); var start = await service.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var note = await service.Record(company, start.OnboardingId, new(Guid.NewGuid(), start.Version, "GL", null, OnboardingEntryType.Note, Text("Discovery")));
        var request = new RegisterOnboardingAttachment(Guid.NewGuid(), note.Version, note.CreatedId!.Value, new("trusted/object", "requirements.pdf", "application/pdf", 123));
        Assert.ThrowsAsync<InvalidOperationException>(() => service.RegisterAttachment(company, start.OnboardingId, request));
        await Custom(company, files: [new Files(company)]).RegisterAttachment(company, start.OnboardingId, request);
        Assert.That((await service.Attachments(company, start.OnboardingId, note.CreatedId.Value)).Single().File.Filename, Is.EqualTo("requirements.pdf"));
        await using var db = Database();
        foreach (var sql in new[] { "UPDATE onboarding.onboarding_attachment SET filename = 'changed'",
            "UPDATE onboarding.onboarding_entry SET author_id = 'changed'", "DELETE FROM onboarding.onboarding_operation" })
        {
            var error = Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.That(error!.SqlState, Is.EqualTo("23514"));
        }
    }

    [Test]
    public async Task Local_binding_is_explicit_pinned_and_cannot_be_silently_replaced()
    {
        Assert.ThrowsAsync<InvalidOperationException>(() => Custom(company, [new Binding(Guid.Empty)]).Start(company, new(Guid.NewGuid(), Guid.NewGuid())));
        var service = Custom(company, [new Binding(company)]);
        var started = await service.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        Assert.ThrowsAsync<InvalidOperationException>(() => Custom(company, [new Binding(Guid.NewGuid())]).Cancel(company, started.OnboardingId, new(Guid.NewGuid(), started.Version, "Wrong binding")));
        await using var db = Database();
        Assert.That((await db.CompanyBindings.SingleAsync()).CompanyId, Is.EqualTo(company));
    }

    [Test]
    public async Task Reference_versions_are_revalidated_and_untrusted_labels_are_not_retained()
    {
        var validator = new References(company);
        var service = Custom(company, references: [validator], requiredReference: true);
        var start = await service.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var item = (await service.Items(company, start.OnboardingId)).Rows.Single();
        var linked = await service.Link(company, start.OnboardingId, item.Id, new(Guid.NewGuid(), start.Version, "Review evidence", new("GL", "account", Guid.NewGuid(), "FORGED")));
        Assert.That((await service.ItemDetail(company, start.OnboardingId, item.Id)).ConfigurationReference!.Label, Is.EqualTo("Trusted account"));
        validator.Version = Guid.NewGuid();
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Verify(company, start.OnboardingId, item.Id, new(Guid.NewGuid(), linked.Version, "Changed reference")));
        Assert.That((await Service("Verify").Preview(company, start.OnboardingId, "Verify", item.Id)).Evaluation.Outcome, Is.EqualTo("denied"));
        Assert.That((await service.Detail(company, start.OnboardingId)).Onboarding.Version, Is.EqualTo(linked.Version));
    }

    [Test]
    public async Task Failed_receipt_rolls_back_entry_and_root_version_and_EF_rejects_direct_edits()
    {
        var start = await Start();
        await using var db = Database();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION onboarding.fail_test_receipt() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Injected receipt failure' USING ERRCODE = '23514'; END $$;
            CREATE TRIGGER test_receipt BEFORE INSERT ON onboarding.onboarding_operation FOR EACH ROW
              EXECUTE FUNCTION onboarding.fail_test_receipt();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => Service().Record(company, start.OnboardingId,
            new(Guid.NewGuid(), start.Version, "GL", null, OnboardingEntryType.Note, Text("Must roll back"))));
        Assert.That((await Service().Detail(company, start.OnboardingId)).Onboarding.Version, Is.EqualTo(start.Version));
        Assert.That((await Service().History(company, start.OnboardingId)).Rows, Has.Count.EqualTo(1));
        var item = await db.Items.FirstAsync(); item.Version = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Test]
    public async Task Concurrent_completion_and_required_promotion_cannot_both_succeed()
    {
        var start = await Start(); var id = start.OnboardingId;
        var items = (await Service().Items(company, id)).Rows;
        var chart = items.Single(i => i.Definition.Id == "gl.chart"); var policy = items.Single(i => i.Definition.Id == "gl.policy");
        var first = await Service().Verify(company, id, chart.Id, new(Guid.NewGuid(), start.Version, "Chart"));
        var decision = await Service().Record(company, id, new(Guid.NewGuid(), first.Version, "GL", policy.Id, OnboardingEntryType.Decision, Text("Policy")));
        var verified = await Service().Verify(company, id, policy.Id, new(Guid.NewGuid(), decision.Version, "Review policy"));
        var note = await Service().Record(company, id, new(Guid.NewGuid(), verified.Version, "GL", null, OnboardingEntryType.Note, Text("New required work")));
        async Task<bool> Attempt(Func<Task> action)
        {
            try { await action(); return true; }
            catch (Exception e) when (e is DbUpdateConcurrencyException or OperationBlockedException) { return false; }
        }
        var results = await Task.WhenAll(
            Attempt(async () => await Service().Complete(company, id, new(Guid.NewGuid(), note.Version, "Finish"))),
            Attempt(async () => await Service().Promote(company, id, new(Guid.NewGuid(), note.Version, note.CreatedId!.Value, "GL", "GL.setup", "Required follow-up", OnboardingItemKind.Task, true, "New requirement"))));
        Assert.That(results.Count(x => x), Is.EqualTo(1));
    }

    [Test]
    public async Task Legacy_fiscal_year_task_is_not_silently_replaced_by_new_GL_period_requirements()
    {
        var access = new Access(company);
        OnboardingService WithCatalog(OnboardingCatalog definitions) => new(source, TimeProvider.System, new Actor(), access, access, definitions, [], [], []);
        var legacy = WithCatalog(new OnboardingCatalog([new CatalogTests.Contributor("GL", CatalogTests.Item("gl.fiscal-year") with { Title = "Document the fiscal year" })]));
        var start = await legacy.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var modern = WithCatalog(new OnboardingCatalog([new DERP.GL.GeneralLedgerOnboarding()]));
        var retained = (await modern.Items(company, start.OnboardingId)).Rows.Single();
        Assert.That(retained.Definition.Version, Is.EqualTo(1));
        Assert.That(retained.Definition.RequiresReference, Is.False);
        await modern.Verify(company, start.OnboardingId, retained.Id, new(Guid.NewGuid(), start.Version, "Reviewed documentary task under its original requirements"));
        Assert.That((await modern.Items(company, start.OnboardingId)).Rows.Single().Status, Is.EqualTo(OnboardingItemStatus.Completed));
    }

    [Test]
    public async Task Changed_contributors_do_not_change_retained_typed_questions_or_answers()
    {
        var access = new Access(company);
        OnboardingService Questions(OnboardingAnswerKind kind, int version) => new(source, TimeProvider.System, new Actor(), access, access,
            new OnboardingCatalog([new CatalogTests.Contributor("GL", new OnboardingItemDefinition { Id = "gl.question",
                Title = "Use calendar year?", Kind = OnboardingItemKind.Question, Required = true, AnswerKind = kind, Version = version })]), [], [], []);
        var original = Questions(OnboardingAnswerKind.Boolean, 1);
        var start = await original.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var item = (await original.Items(company, start.OnboardingId)).Rows.Single();
        var changed = Questions(OnboardingAnswerKind.Text, 2);
        Assert.ThrowsAsync<ArgumentException>(() => changed.Record(company, start.OnboardingId, new(Guid.NewGuid(), start.Version, "GL", item.Id,
            OnboardingEntryType.Answer, Text("not a boolean"))));
        var answered = await changed.Record(company, start.OnboardingId, new(Guid.NewGuid(), start.Version, "GL", item.Id,
            OnboardingEntryType.Answer, System.Text.Json.JsonSerializer.SerializeToElement(false)));
        var verified = await changed.Verify(company, start.OnboardingId, item.Id, new(Guid.NewGuid(), answered.Version, "Reviewed false answer"));
        Assert.That((await changed.ItemDetail(company, start.OnboardingId, item.Id)).Definition.Version, Is.EqualTo(1));
        Assert.That((await changed.History(company, start.OnboardingId, item.Id)).Rows.Single(e => e.EntryType == OnboardingEntryType.Answer).Content.ValueKind,
            Is.EqualTo(System.Text.Json.JsonValueKind.False));
        Assert.That(verified.Evaluation.DefinitionVersion, Is.EqualTo(1));
    }

    [Test]
    public async Task Zero_required_onboarding_completes_explicitly_and_cancelled_records_are_frozen()
    {
        var service = Service(empty: true); var start = await service.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        Assert.That((await service.Progress(company, start.OnboardingId)).CanComplete, Is.True);
        Assert.That(start.Status, Is.EqualTo(OnboardingStatus.InProgress));
        var complete = await service.Complete(company, start.OnboardingId, new(Guid.NewGuid(), start.Version, "Nothing required"));
        var next = await service.Start(company, new(Guid.NewGuid(), Guid.NewGuid()));
        var cancelled = await service.Cancel(company, next.OnboardingId, new(Guid.NewGuid(), next.Version, "Withdraw"));
        Assert.ThrowsAsync<OperationBlockedException>(() => service.Complete(company, next.OnboardingId, new(Guid.NewGuid(), cancelled.Version, "Cannot complete")));
        Assert.That(complete.Status, Is.EqualTo(OnboardingStatus.Completed));
    }
}
