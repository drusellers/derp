using System.Data;
using System.Text.Json.Serialization;
using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.UserInterfaceManagement;

public sealed record RoleLayoutEditState(RoleLayoutBinding Binding, LayoutSnapshot? Layout, string Source);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveRoleLayoutEdit(Guid? ExpectedAssignmentVersion, Guid? SourceLayoutId, Guid? SourceLayoutVersion,
    IReadOnlyList<PlacementWrite> Placements);

public sealed partial class ScreenLayoutStore
{
    public async Task<RoleLayoutEditState> GetRoleLayoutEditState(string screenKey, string roleKey, CancellationToken ct)
    {
        await Require("ReadScreenLayouts", Guid.Empty, ct);
        await Require("ManageScreenLayouts", Guid.Empty, ct);
        ValidateRoleScreen(screenKey, roleKey);
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var binding = await db.RoleOverrides.AsNoTracking().SingleOrDefaultAsync(o => o.ScreenKey == screenKey && o.RoleKey == roleKey, ct);
        var selected = await EffectiveSelectionQuery(db, screenKey, roleKey).FirstOrDefaultAsync(ct);
        LayoutSnapshot? payload = null;
        if (selected is not null)
        {
            await Require("ReadScreenLayouts", selected.Layout.Id, ct);
            var layout = await db.Layouts.AsNoTracking().Include(l => l.Placements.OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Take(129))
                .SingleAsync(l => l.Id == selected.Layout.Id, ct);
            payload = Snapshot(layout);
        }
        await tx.CommitAsync(ct);
        return new(new(screenKey, roleKey, binding?.LayoutId, binding?.Version), payload, selected?.Source ?? "code");
    }

    /// <summary>Copy-on-write: no shared/global template is edited; creation and assignment commit together.</summary>
    public async Task<RoleLayoutBinding> SaveRoleLayoutEdit(string screenKey, string roleKey, SaveRoleLayoutEdit request, CancellationToken ct)
    {
        await Require("ManageScreenLayouts", Guid.Empty, ct);
        await Require("ReadScreenLayouts", Guid.Empty, ct);
        ArgumentNullException.ThrowIfNull(request);
        ValidateRoleScreen(screenKey, roleKey);
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid actor is required.");
        var placements = catalog.Normalize(screenKey, request.Placements);
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"ui.layout:" + screenKey}, 0))", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('derp.actor', {actor.ActorId}, true)", ct);
        var binding = await db.RoleOverrides.SingleOrDefaultAsync(o => o.ScreenKey == screenKey && o.RoleKey == roleKey, ct);
        if (binding?.Version != request.ExpectedAssignmentVersion) throw new DbUpdateConcurrencyException();
        var selected = await EffectiveSelectionQuery(db, screenKey, roleKey).FirstOrDefaultAsync(ct);
        if (selected?.Layout.Id != request.SourceLayoutId || selected?.Layout.Version != request.SourceLayoutVersion)
            throw new DbUpdateConcurrencyException();
        if (selected is not null)
        {
            await Require("ReadScreenLayouts", selected.Layout.Id, ct);
            // Serialize with direct SQL source edits too; child revision triggers take this parent lock.
            var source = await db.Layouts.FromSqlInterpolated($"SELECT * FROM ui.screen_layouts WHERE id = {selected.Layout.Id} FOR UPDATE")
                .SingleOrDefaultAsync(ct);
            if (source?.Version != request.SourceLayoutVersion) throw new DbUpdateConcurrencyException();
        }
        var id = Guid.NewGuid();
        var layout = new ScreenLayout { Id = id, ScreenKey = screenKey, Name = $"{ErpRoles.Get(roleKey).Name} layout · {id:N}" };
        db.Layouts.Add(layout);
        await db.SaveChangesAsync(ct);
        db.Placements.AddRange(placements.Select(p => new WidgetPlacement
        {
            Id = Guid.NewGuid(), LayoutId = id, WidgetKey = p.WidgetKey, RegionKey = p.RegionKey,
            SortOrder = p.SortOrder, IsVisible = p.IsVisible, ColumnStart = p.ColumnStart, ColumnSpan = p.ColumnSpan,
            RowStart = p.RowStart, RowSpan = p.RowSpan, Configuration = p.Configuration.GetRawText(), ConfigurationVersion = p.ConfigurationVersion
        }));
        await db.SaveChangesAsync(ct);
        // Placement triggers revised the parent. Keep EF's tracked concurrency value current.
        await db.Entry(layout).ReloadAsync(ct);
        if (binding is null)
        {
            binding = new RoleLayoutOverride { Id = Guid.NewGuid(), ScreenKey = screenKey, RoleKey = roleKey };
            db.RoleOverrides.Add(binding);
        }
        binding.LayoutId = id;
        if (db.Entry(binding).State != EntityState.Added) db.Entry(binding).Property(o => o.LayoutId).IsModified = true;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(screenKey, roleKey, binding.LayoutId, binding.Version);
    }
}
