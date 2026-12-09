using System.Data;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL;

public sealed record DimensionCatalog(IReadOnlyList<FinancialDimension> Dimensions, IReadOnlyList<FinancialDimensionValue> Values,
    IReadOnlyList<DimensionSet> Sets, IReadOnlyList<DimensionSetMember> Members);
public sealed record CreateDimension(Guid Id, string Code, string Name);
public sealed record CreateDimensionValue(Guid Id, Guid DimensionId, string Code, string Name);
public sealed record SetDimensionActivation(Guid Id, Guid ExpectedVersion, bool Active);
public sealed record ResolveDimensionSet(Guid LedgerId, IReadOnlyList<Guid> ValueIds);

public sealed class DimensionOperations(NpgsqlDataSource source, IOperationAuthorizer authorizer, ICurrentActor actor, TimeProvider clock)
{
    public Task<DimensionCatalog> List(CancellationToken ct = default) => Run("ReadDimensions", false, async db =>
        new DimensionCatalog(await db.FinancialDimensions.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct),
            await db.FinancialDimensionValues.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct),
            await db.DimensionSets.AsNoTracking().OrderBy(x => x.CanonicalKey).ToListAsync(ct),
            await db.DimensionSetMembers.AsNoTracking().OrderBy(x => x.DimensionId).ToListAsync(ct)), ct);

    public Task<FinancialDimension> Create(CreateDimension request, CancellationToken ct = default) => Run("MaintainDimensions", true, async db =>
    {
        var ledger = await FinancialContextResolver.Ledger(db, null, ct); var code = Code(request.Code); var name = Name(request.Name); Id(request.Id);
        var existing = await db.FinancialDimensions.SingleOrDefaultAsync(x => x.Id == request.Id, ct);
        if (existing is not null)
        {
            if (existing.LegalEntityId != ledger.LegalEntityId || existing.Code != code || existing.Name != name) throw new InvalidOperationException("Dimension identity belongs to another request.");
            return existing;
        }
        var row = new FinancialDimension(request.Id, ledger.LegalEntityId, code, name); db.Add(row); await db.SaveChangesAsync(ct); return row;
    }, ct);
    public Task<FinancialDimensionValue> CreateValue(CreateDimensionValue request, CancellationToken ct = default) => Run("MaintainDimensions", true, async db =>
    {
        var ledger = await FinancialContextResolver.Ledger(db, null, ct); var code = Code(request.Code); var name = Name(request.Name); Id(request.Id);
        if (!await db.FinancialDimensions.AnyAsync(x => x.Id == request.DimensionId && x.LegalEntityId == ledger.LegalEntityId && x.IsActive, ct))
            throw new ArgumentException("Choose an active owned dimension.");
        var existing = await db.FinancialDimensionValues.SingleOrDefaultAsync(x => x.Id == request.Id, ct);
        if (existing is not null)
        {
            if (existing.DimensionId != request.DimensionId || existing.Code != code || existing.Name != name) throw new InvalidOperationException("Value identity belongs to another request.");
            return existing;
        }
        var row = new FinancialDimensionValue(request.Id, request.DimensionId, code, name); db.Add(row); await db.SaveChangesAsync(ct); return row;
    }, ct);
    public Task<DimensionSet> Resolve(ResolveDimensionSet request, CancellationToken ct = default) => Run("MaintainDimensions", true,
        db => ResolveInTransaction(db, request.LedgerId, request.ValueIds, ct), ct);
    public Task<FinancialDimension> Activate(SetDimensionActivation request, CancellationToken ct = default) => Run("MaintainDimensions", true, async db =>
    {
        var row = await db.FinancialDimensions.FromSqlInterpolated($"SELECT * FROM gl.financial_dimensions WHERE id = {request.Id} FOR UPDATE").SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Dimension was not found.");
        Version(row.Version, request.ExpectedVersion); row.IsActive = request.Active; await db.SaveChangesAsync(ct); return row;
    }, ct);
    public Task<FinancialDimensionValue> ActivateValue(SetDimensionActivation request, CancellationToken ct = default) => Run("MaintainDimensions", true, async db =>
    {
        var row = await db.FinancialDimensionValues.FromSqlInterpolated($"SELECT * FROM gl.financial_dimension_values WHERE id = {request.Id} FOR UPDATE").SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Dimension value was not found.");
        Version(row.Version, request.ExpectedVersion); row.IsActive = request.Active; await db.SaveChangesAsync(ct); return row;
    }, ct);

    internal static async Task<DimensionSet> ResolveInTransaction(GlDbContext db, Guid ledgerId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids is null || ids.Count > 32 || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count)
            throw new ArgumentException("Choose at most 32 distinct dimension values.");
        var ledger = await FinancialContextResolver.Ledger(db, ledgerId == Guid.Empty ? null : ledgerId, ct);
        var ordered = ids.OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToArray();
        var key = ordered.Length == 0 ? "_" : string.Join(",", ordered.Select(x => x.ToString("D")));
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({ledger.Id.ToString() + key}, 7354))", ct);
        var existing = await db.DimensionSets.SingleOrDefaultAsync(x => x.LedgerId == ledger.Id && x.CanonicalKey == key, ct);
        if (existing is not null) return existing;
        var values = await db.FinancialDimensionValues.Where(x => ordered.Contains(x.Id)).ToListAsync(ct);
        if (values.Count != ordered.Length || values.Select(x => x.DimensionId).Distinct().Count() != values.Count)
            throw new ArgumentException("Use one existing value per dimension.");
        var dimensions = await db.FinancialDimensions.Where(x => values.Select(v => v.DimensionId).Contains(x.Id)).ToListAsync(ct);
        if (values.Any(x => !x.IsActive) || dimensions.Any(x => !x.IsActive || x.LegalEntityId != ledger.LegalEntityId))
            throw new ArgumentException("Choose active dimensions and values owned by this ledger's legal entity.");
        var set = new DimensionSet(ledger.Id, key); db.Add(set); await db.SaveChangesAsync(ct);
        db.AddRange(values.Select(x => new DimensionSetMember(set.Id, x.DimensionId, x.Id))); await db.SaveChangesAsync(ct); return set;
    }

    internal static async Task EnsureEmpty(GlDbContext db, JournalEntry journal, CancellationToken ct)
    {
        if (journal.Postings.Any(x => x.DimensionSetId is null))
        {
            var id = Guid.NewGuid();
            var ledger = await FinancialContextResolver.Ledger(db, journal.LedgerId, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO gl.dimension_sets (id, ledger_id, canonical_key, created_at, created_by, version) VALUES ({id}, {journal.LedgerId}, '_', {ledger.CreatedAt}, {ledger.CreatedBy}, {Guid.NewGuid()}) ON CONFLICT (ledger_id, canonical_key) DO NOTHING", ct);
            var empty = await db.DimensionSets.AsNoTracking().SingleAsync(x => x.LedgerId == journal.LedgerId && x.CanonicalKey == "_", ct);
            foreach (var line in journal.Postings.Where(x => x.DimensionSetId is null)) line.DimensionSetId = empty.Id;
        }
    }
    internal static async Task Validate(GlDbContext db, JournalEntry journal, CancellationToken ct)
    {
        var ids = journal.Postings.Select(x => x.DimensionSetId!.Value).Distinct().ToArray();
        var sets = await db.DimensionSets.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        if (sets.Count != ids.Length || sets.Any(x => x.LedgerId != journal.LedgerId)) throw new InvalidOperationException("Dimension sets must belong to the journal ledger.");
        var members = await db.DimensionSetMembers.AsNoTracking().Where(x => ids.Contains(x.DimensionSetId)).ToListAsync(ct);
        var dimensionIds = members.Select(x => x.DimensionId).Distinct().ToArray(); var valueIds = members.Select(x => x.ValueId).Distinct().ToArray();
        var dimensions = await db.FinancialDimensions.FromSqlInterpolated($"SELECT * FROM gl.financial_dimensions WHERE id = ANY({dimensionIds}) ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct);
        var values = await db.FinancialDimensionValues.FromSqlInterpolated($"SELECT * FROM gl.financial_dimension_values WHERE id = ANY({valueIds}) ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct);
        if (journal.ReversesJournalId is null && (dimensions.Any(x => !x.IsActive) || values.Any(x => !x.IsActive)))
            throw new InvalidOperationException("New posting requires active dimensions and values.");
    }
    private async Task<T> Run<T>(string permission, bool writes, Func<GlDbContext, Task<T>> action, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("Dimension access denied.");
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var tx = await connection.BeginTransactionAsync(writes ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, ct);
            await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection)
                .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options) { DimensionWorkflow = writes };
            await db.Database.UseTransactionAsync(tx, ct);
            try
            {
                var ledger = await FinancialContextResolver.Ledger(db, null, ct);
                if (!await authorizer.IsAllowed(writes ? "ConfigureLedger" : "ReadLedger", ledger.Id, ct)
                    || !await authorizer.IsAllowed("ReadLegalEntity", ledger.LegalEntityId, ct)) throw new UnauthorizedAccessException("Financial context access denied.");
                var result = await action(db); await tx.CommitAsync(ct); return result;
            }
            catch (Exception ex) when (writes && attempt < 3 && Retry(ex)) { }
        }
    }
    private static bool Retry(Exception ex) => ex is PostgresException { SqlState: "40001" or "40P01" or "23505" } || ex.InnerException is not null && Retry(ex.InnerException);
    private static void Id(Guid id) { if (id == Guid.Empty) throw new ArgumentException("Nonempty identity required."); }
    private static void Version(Guid actual, Guid expected) { if (expected == Guid.Empty || actual != expected) throw new DbUpdateConcurrencyException("Classification changed; reload it."); }
    private static string Code(string code)
    {
        var value = code?.Trim().ToUpperInvariant() ?? "";
        if (value.Length is < 1 or > 50 || value.Any(x => !char.IsAsciiLetterOrDigit(x) && x is not ('-' or '_'))) throw new ArgumentException("Use a code of 1–50 ASCII letters, digits, '-' or '_'.");
        return value;
    }
    private static string Name(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 200 && !name.Any(char.IsControl)
        ? name.Trim() : throw new ArgumentException("A name of 1–200 characters is required.");
}
