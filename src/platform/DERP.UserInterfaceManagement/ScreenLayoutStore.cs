using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.UserInterfaceManagement;

/// <summary>Global presentation configuration only. Business widget authorization remains independent.</summary>
public sealed partial class ScreenLayoutStore(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer, IScreenLayoutValidator catalog)
{
    private UiDbContext Context() => new(new DbContextOptionsBuilder<UiDbContext>().UseNpgsql(source, p => p.UseParadeDb())
        .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
    private async Task Require(string permission, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, id, ct)) throw new UnauthorizedAccessException("Layout access denied.");
    }

    // Called only after a native endpoint resolves/authorizes its context; only global presentation metadata is returned.
    public async Task<LayoutSelection?> Selection(string screenKey, CancellationToken ct)
    {
        await using var db = Context();
        return await db.Layouts.AsNoTracking().Where(l => l.ScreenKey == screenKey && l.IsDefault)
            .Select(l => new LayoutSelection(l.Id, l.Version)).SingleOrDefaultAsync(ct);
    }
    public async Task<LayoutSnapshot?> Payload(LayoutSelection selection, CancellationToken ct)
    {
        await using var db = Context();
        var row = await db.Layouts.AsNoTracking().Include(l => l.Placements.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Take(129))
            .SingleOrDefaultAsync(l => l.Id == selection.Id && l.Version == selection.Version, ct);
        return row is null ? null : Snapshot(row);
    }
    public async Task<LayoutSnapshot> Get(Guid id, CancellationToken ct)
    {
        await Require("ReadScreenLayouts", id, ct);
        await using var db = Context();
        return Snapshot(await db.Layouts.AsNoTracking().Include(l => l.Placements.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Take(129)).SingleOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new KeyNotFoundException());
    }
    public async Task<IReadOnlyList<LayoutSummary>> List(string screenKey, int limit, int offset, CancellationToken ct)
    {
        await Require("ReadScreenLayouts", Guid.Empty, ct);
        if (limit is < 1 or > 100 || offset < 0) throw new ArgumentException("Layout list requires limit 1–100 and nonnegative offset.");
        await using var db = Context();
        return await db.Layouts.AsNoTracking().Where(l => l.ScreenKey == screenKey).OrderBy(l => l.Name).ThenBy(l => l.Id)
            .Select(l => new LayoutSummary(l.Id, l.Name, l.IsDefault, l.Version)).Skip(offset).Take(limit).ToListAsync(ct);
    }
    public async Task<LayoutSnapshot> Save(Guid id, SaveScreenLayout request, CancellationToken ct)
    {
        await Require("ManageScreenLayouts", id, ct);
        ArgumentNullException.ThrowIfNull(request);
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200)
            throw new ArgumentException("A layout UUID and name (up to 200 characters) are required.");
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid actor is required.");
        var placements = catalog.Normalize(request.ScreenKey, request.Placements);
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"ui.layout:" + request.ScreenKey}, 0))", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('derp.actor', {actor.ActorId}, true)", ct);
        var row = await db.Layouts.SingleOrDefaultAsync(l => l.Id == id, ct);
        if (row?.Version != request.ExpectedVersion) throw new DbUpdateConcurrencyException();
        if (row is not null && row.ScreenKey != request.ScreenKey) throw new ArgumentException("A layout cannot change screens.");
        if (request.IsDefault)
        {
            var previous = await db.Layouts.Where(l => l.ScreenKey == request.ScreenKey && l.IsDefault && l.Id != id).ToListAsync(ct);
            foreach (var other in previous)
            {
                await Require("ManageScreenLayouts", other.Id, ct);
                other.IsDefault = false;
            }
            await db.SaveChangesAsync(ct);
        }
        if (row is null) { row = new ScreenLayout { Id = id, ScreenKey = request.ScreenKey }; db.Layouts.Add(row); }
        row.Name = request.Name.Trim(); row.IsDefault = request.IsDefault;
        if (db.Entry(row).State != EntityState.Added) db.Entry(row).Property(l => l.Name).IsModified = true;
        await db.SaveChangesAsync(ct);
        var placementIds = placements.Select(p => p.Id).ToArray();
        if (await db.Placements.AnyAsync(p => placementIds.Contains(p.Id) && p.LayoutId != id, ct))
            throw new ArgumentException("Placement UUIDs must belong to this layout.");
        var old = await db.Placements.Where(p => p.LayoutId == id).ToListAsync(ct);
        db.Placements.RemoveRange(old);
        await db.SaveChangesAsync(ct);
        var replacements = placements.Select(p => new WidgetPlacement { Id = p.Id, LayoutId = id, WidgetKey = p.WidgetKey,
            RegionKey = p.RegionKey, SortOrder = p.SortOrder, Configuration = p.Configuration.GetRawText(),
            ConfigurationVersion = p.ConfigurationVersion, IsVisible = p.IsVisible, ColumnStart = p.ColumnStart,
            ColumnSpan = p.ColumnSpan, RowStart = p.RowStart, RowSpan = p.RowSpan }).ToList();
        db.Placements.AddRange(replacements);
        await db.SaveChangesAsync(ct);
        // Child triggers advance the aggregate revision, including for supported out-of-band SQL changes.
        await db.Entry(row).ReloadAsync(ct);
        await tx.CommitAsync(ct);
        row.Placements = replacements;
        return Snapshot(row);
    }
    private static LayoutSnapshot Snapshot(ScreenLayout row)
    {
        if (row.Placements.Count > 128) throw new InvalidOperationException("Saved layout exceeds 128 placements.");
        return new(row.Id, row.ScreenKey, row.Name, row.Scope, row.IsDefault,
        row.Version, row.CreatedAt, row.ModifiedAt, Array.AsReadOnly(row.Placements.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Select(p =>
        {
            return new PlacementWrite(p.Id, p.WidgetKey, p.RegionKey, p.SortOrder, ParseConfiguration(p.Configuration),
                p.ConfigurationVersion, p.IsVisible, p.ColumnStart, p.ColumnSpan, p.RowStart, p.RowSpan);
        }).ToArray()));
    }
    private static JsonElement ParseConfiguration(string json)
    {
        try { using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 }); return document.RootElement.Clone(); }
        catch (JsonException) { return JsonSerializer.SerializeToElement<object?>(null); } // Runtime rejects this placement without loading it.
    }
}
