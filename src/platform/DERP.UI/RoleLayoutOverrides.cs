using System.Text.Json.Serialization;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.UI;

/// <summary>A public workspace presentation preference, never an IAM role/permission assignment.</summary>
public sealed class RoleLayoutOverride : Entity<Guid>
{
    public string ScreenKey { get; set; } = "";
    public string RoleKey { get; set; } = "";
    public Guid? LayoutId { get; set; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveRoleLayoutOverride(Guid? LayoutId, Guid? ExpectedVersion);
public sealed record RoleLayoutBinding(string ScreenKey, string RoleKey, Guid? LayoutId, Guid? Version);
public sealed record EffectiveLayoutSelection(LayoutSelection Layout, string Source);

public sealed partial class ScreenLayoutStore
{
    private void ValidateRoleScreen(string screenKey, string roleKey)
    {
        if (!ErpRoles.All.Any(r => r.Id == roleKey)) throw new ArgumentException("Unknown workspace role.");
        _ = catalog.Normalize(screenKey, []); // Code owns screens, not the assignment table.
    }

    // Public/shared presentation metadata only. No business reads or permission decisions are cached.
    public async Task<EffectiveLayoutSelection?> EffectiveSelection(string screenKey, string roleKey, CancellationToken ct)
    {
        ValidateRoleScreen(screenKey, roleKey);
        await using var db = Context();
        return await EffectiveSelectionQuery(db, screenKey, roleKey).FirstOrDefaultAsync(ct);
    }

    private static IQueryable<EffectiveLayoutSelection> EffectiveSelectionQuery(UiDbContext db, string screenKey, string roleKey) =>
        from layout in db.Layouts.AsNoTracking()
            join choice in db.RoleOverrides.AsNoTracking().Where(o => o.ScreenKey == screenKey && o.RoleKey == roleKey)
                on (Guid?)layout.Id equals choice.LayoutId into choices
            from choice in choices.DefaultIfEmpty()
            where layout.ScreenKey == screenKey && (layout.IsDefault || choice != null)
            orderby choice != null descending
            select new EffectiveLayoutSelection(new LayoutSelection(layout.Id, layout.Version), choice != null ? "role" : "global")
        ;

    public async Task<RoleLayoutBinding> GetRoleOverride(string screenKey, string roleKey, CancellationToken ct)
    {
        await Require("ReadScreenLayouts", Guid.Empty, ct);
        ValidateRoleScreen(screenKey, roleKey);
        await using var db = Context();
        var row = await db.RoleOverrides.AsNoTracking().SingleOrDefaultAsync(o => o.ScreenKey == screenKey && o.RoleKey == roleKey, ct);
        return new(screenKey, roleKey, row?.LayoutId, row?.Version);
    }

    public async Task<RoleLayoutBinding> SaveRoleOverride(string screenKey, string roleKey, SaveRoleLayoutOverride request, CancellationToken ct)
    {
        await Require("ManageScreenLayouts", Guid.Empty, ct);
        ArgumentNullException.ThrowIfNull(request);
        ValidateRoleScreen(screenKey, roleKey);
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid actor is required.");
        if (request.LayoutId is { } target) await Require("ReadScreenLayouts", target, ct);
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"ui.layout:" + screenKey}, 0))", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('derp.actor', {actor.ActorId}, true)", ct);
        var row = await db.RoleOverrides.SingleOrDefaultAsync(o => o.ScreenKey == screenKey && o.RoleKey == roleKey, ct);
        if (row?.Version != request.ExpectedVersion) throw new DbUpdateConcurrencyException();
        if (request.LayoutId is { } layoutId
            && !await db.Layouts.AnyAsync(l => l.Id == layoutId && l.ScreenKey == screenKey, ct))
            throw new ArgumentException("The assigned layout must exist and belong to this screen.");
        if (row is null)
        {
            row = new RoleLayoutOverride { Id = Guid.NewGuid(), ScreenKey = screenKey, RoleKey = roleKey };
            db.RoleOverrides.Add(row);
        }
        row.LayoutId = request.LayoutId;
        if (db.Entry(row).State != EntityState.Added) db.Entry(row).Property(o => o.LayoutId).IsModified = true;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(screenKey, roleKey, row.LayoutId, row.Version);
    }
}
