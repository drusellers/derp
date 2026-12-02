using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Onboarding;

public sealed partial class OnboardingService(
    NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer, IOnboardingCompanyAuthorizer companies,
    OnboardingCatalog catalog, IEnumerable<IOnboardingReferenceValidator> validators,
    IEnumerable<IOnboardingAttachmentStorage> storage,
    IEnumerable<IOnboardingDatabaseBinding> bindings) : IOnboardingService
{
    private OnboardingDbContext Context() => new(new DbContextOptionsBuilder<OnboardingDbContext>()
        .UseNpgsql(source, pg => pg.UseParadeDb())
        .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);

    private async Task<bool> Allowed(Guid company, string operation, Guid resource, string? module, CancellationToken ct) =>
        company != Guid.Empty && await companies.IsAllowed(company, operation, module, ct)
        && await authorizer.IsAllowed("Onboarding." + operation, resource, ct);

    private async Task Require(Guid company, string operation, Guid resource, string? module, CancellationToken ct)
    {
        if (!await Allowed(company, operation, resource, module, ct)) throw new UnauthorizedAccessException("Onboarding access denied.");
    }

    private static OnboardingModuleSection[] Sections(CompanyOnboarding root) =>
        JsonSerializer.Deserialize<OnboardingModuleSection[]>(root.DefinitionSnapshot, OnboardingCatalog.Json)!;
    private static OnboardingItemDefinition Definition(OnboardingItem item) =>
        JsonSerializer.Deserialize<OnboardingItemDefinition>(item.DefinitionSnapshot, OnboardingCatalog.Json)!;
    private static OnboardingReference? Reference(OnboardingItem item) => item.ConfigurationReference is null ? null :
        JsonSerializer.Deserialize<OnboardingReference>(item.ConfigurationReference, OnboardingCatalog.Json);

    private async Task ReadModules(CompanyOnboarding root, CancellationToken ct)
    {
        foreach (var module in Sections(root).Select(s => s.ModuleId).Distinct())
            await Require(root.CompanyId, "Read", root.Id, module, ct);
    }

    private static async Task<CompanyOnboarding> Root(OnboardingDbContext db, Guid company, Guid id, bool locked, CancellationToken ct) =>
        (locked
            ? await db.Onboardings.FromSqlInterpolated($"SELECT * FROM onboarding.onboarding WHERE company_id = {company} AND id = {id} FOR UPDATE").SingleOrDefaultAsync(ct)
            : await db.Onboardings.SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct))
        ?? throw new KeyNotFoundException("Onboarding was not found.");

    private static async Task<OnboardingItem> Item(OnboardingDbContext db, CompanyOnboarding root, Guid id, CancellationToken ct) =>
        await db.Items.SingleOrDefaultAsync(i => i.CompanyId == root.CompanyId && i.OnboardingId == root.Id && i.Id == id, ct)
        ?? throw new KeyNotFoundException("Onboarding item was not found.");

    private static async Task<OnboardingEntry> Entry(OnboardingDbContext db, CompanyOnboarding root, Guid id, CancellationToken ct) =>
        await db.Entries.SingleOrDefaultAsync(e => e.CompanyId == root.CompanyId && e.OnboardingId == root.Id && e.Id == id, ct)
        ?? throw new KeyNotFoundException("Onboarding entry was not found.");

    private static void Editable(OnboardingItem item)
    {
        if (item.Status is OnboardingItemStatus.Completed or OnboardingItemStatus.Skipped)
            throw new InvalidOperationException("Reopen this item before changing it.");
    }
    private static void Reason(string value) => OnboardingCatalog.Text(value, 4000);
    private string Actor()
    {
        OnboardingCatalog.Text(actor.ActorId, 200); return actor.ActorId!;
    }
    private static void Page(int limit, int offset)
    {
        if (limit is < 1 or > 200 || offset is < 0 or > 1000000) throw new ArgumentException("Limit must be 1–200 and offset 0–1000000.");
    }

    private async Task CheckBinding(OnboardingDbContext db, Guid company, bool start, CancellationToken ct)
    {
        var configured = bindings.ToArray();
        if (configured.Length == 0) return; // Non-local hosts prove company ownership through their authorization/validators.
        if (configured.Length != 1 || configured[0].CompanyId != Guid.Empty && configured[0].CompanyId != company)
            throw new InvalidOperationException("The configured company does not match this database. Rebinding is not supported.");
        var current = await db.CompanyBindings.SingleOrDefaultAsync(ct);
        if (current is null && start && configured[0].CompanyId == company) db.CompanyBindings.Add(new() { CompanyId = company });
        else if (current?.CompanyId != company) throw new InvalidOperationException("Initialize the database company with the company starter. Rebinding is not supported.");
    }

    private async Task<T> Read<T>(Guid company, Guid resource, Func<OnboardingDbContext, Task<T>> read, CancellationToken ct)
    {
        await Require(company, "Read", resource, null, ct);
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        return await read(db);
    }

    private async Task<OnboardingReference> ValidateReference(Guid company, OnboardingReference reference, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reference);
        OnboardingCatalog.Identifier(reference.ModuleId); OnboardingCatalog.Identifier(reference.Kind);
        if (reference.Id == Guid.Empty) throw new ArgumentException("A reference UUID is required.");
        var matching = validators.Where(v => v.ModuleId == reference.ModuleId && v.Kind == reference.Kind).ToArray();
        if (matching.Length != 1) throw new InvalidOperationException("No unambiguous company-aware validator is registered for this reference.");
        var trusted = await matching[0].Validate(company, reference with { Label = null, Version = null }, ct);
        if (trusted.ModuleId != reference.ModuleId || trusted.Kind != reference.Kind || trusted.Id != reference.Id)
            throw new InvalidOperationException("Reference validator returned a different identity.");
        if (trusted.Label is not null) OnboardingCatalog.Text(trusted.Label, 400);
        return trusted;
    }

    private OnboardingEntry Append(OnboardingDbContext db, CompanyOnboarding root, string module, Guid? item,
        OnboardingEntryType type, object content, OnboardingStage stage, string? sourceModule = null, Guid? supersedes = null)
    {
        var entry = new OnboardingEntry
        {
            Id = Guid.NewGuid(), CompanyId = root.CompanyId, OnboardingId = root.Id, ItemId = item,
            ModuleId = module, SourceModuleId = sourceModule, EntryType = type, Stage = stage,
            Content = OnboardingCatalog.Serialize(content), AuthorId = Actor(), SupersedesEntryId = supersedes,
            CreatedAt = clock.GetUtcNow()
        };
        db.Entries.Add(entry); return entry;
    }
    private static void Module(CompanyOnboarding root, string module)
    {
        if (!Sections(root).Any(s => s.ModuleId == module)) throw new ArgumentException("Module is not in the retained onboarding definition.");
    }

    private async Task<OnboardingResult> Execute(Guid company, Guid id, Guid command, Guid expected, string operation,
        object request, Guid? itemId, string? module, Func<OnboardingDbContext, CompanyOnboarding, OnboardingItem?, Task<Guid?>> action, CancellationToken ct)
    {
        await Require(company, operation, id, null, ct);
        if (command == Guid.Empty || id == Guid.Empty) throw new ArgumentException("Command and onboarding UUIDs are required.");
        var requestHash = OnboardingCatalog.Hash(OnboardingCatalog.Serialize(new { company, id, itemId, operation, request }));
        var actorId = Actor();
        for (var attempt = 0; ; attempt++)
        {
            await using var db = Context(); db.Workflow = true;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            try
            {
                // Serialize starts, including the singleton local binding, before checking active instances.
                if (operation == "Start") await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(739124610)", ct);
                await CheckBinding(db, company, operation == "Start", ct);
                CompanyOnboarding? root = operation == "Start" ? null : await Root(db, company, id, true, ct);
                if (root is not null) await ReadModules(root, ct);
                var item = itemId is { } iid && root is not null ? await Item(db, root, iid, ct) : null;
                if (item is not null) await Require(company, operation, id, item.ModuleId, ct);
                if (module is not null) await Require(company, operation, id, module, ct);
                if (request is RegisterOnboardingAttachment attachmentRequest && root is not null)
                {
                    var targetEntry = await Entry(db, root, attachmentRequest.EntryId, ct);
                    await Require(company, operation, id, targetEntry.ModuleId, ct);
                }
                var previous = await db.Operations.SingleOrDefaultAsync(o => o.Id == command, ct);
                if (previous is not null)
                {
                    if (previous.CompanyId != company || previous.OnboardingId != id || previous.RequestHash != requestHash || previous.ActorId != actorId)
                        throw new InvalidOperationException("Command UUID was already used with a different request or actor.");
                    if (operation == "Start") await ReadModules(await Root(db, company, id, false, ct), ct);
                    return JsonSerializer.Deserialize<OnboardingResult>(previous.Result, OnboardingCatalog.Json)!;
                }
                if (operation == "Start")
                {
                    var active = await db.Onboardings.FirstOrDefaultAsync(o => o.CompanyId == company &&
                        (o.Status == OnboardingStatus.NotStarted || o.Status == OnboardingStatus.InProgress), ct);
                    if (active is not null) throw new InvalidOperationException($"Active onboarding already exists: {active.Id}");
                    var snapshot = OnboardingCatalog.Serialize(catalog.Snapshot());
                    var now = clock.GetUtcNow();
                    root = new() { Id = id, CompanyId = company, Status = OnboardingStatus.InProgress,
                        CreatedAt = now, StartedAt = now, DefinitionSnapshot = snapshot, DefinitionHash = OnboardingCatalog.Hash(snapshot) };
                    await ReadModules(root, ct);
                    db.Onboardings.Add(root);
                }
                else
                {
                    if (root!.Version != expected || expected == Guid.Empty) throw new DbUpdateConcurrencyException();
                    Gate(operation, root.Status == OnboardingStatus.InProgress);
                }
                var before = operation == "Start" ? null : new { root!.Status, ItemStatus = item?.Status, item?.AssignedTo, item?.ConfigurationReference };
                var created = await action(db, root!, item);
                root.Version = Guid.NewGuid(); root.ModifiedAt = clock.GetUtcNow(); root.ModifiedBy = actorId;
                await db.SaveChangesAsync(ct);
                // The audit interceptor owns the resulting Version.
                var evaluation = OnboardingGraphs.Get(operation).Evaluate(_ => true);
                var result = new OnboardingResult(command, root.Id, root.Version, created, root.Status, evaluation);
                db.Operations.Add(new() { Id = command, CompanyId = company, OnboardingId = id, Operation = operation,
                    ActorId = actorId, RequestHash = requestHash, Result = OnboardingCatalog.Serialize(result),
                    Evidence = OnboardingCatalog.Serialize(new { Before = before, After = new { root.Status, ItemStatus = item?.Status }, evaluation }) });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct); return result;
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex))
            { await tx.RollbackAsync(ct); }
        }
    }

    private static bool Retryable(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException postgres)
                return postgres.SqlState is "40001" or "40P01" || exception is DbUpdateException && postgres.SqlState == "23505";
        return false;
    }

    private static void Gate(string operation, bool active, IReadOnlyDictionary<string, bool>? facts = null)
    {
        var evaluation = OnboardingGraphs.Get(operation).Evaluate(node => node switch
        {
            "permitted" => true, "active" => active, _ => facts?.GetValueOrDefault(node) ?? true
        });
        if (evaluation.Outcome != "allowed") throw new OperationBlockedException(operation, evaluation);
    }
}
