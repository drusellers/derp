using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.UserInterfaceManagement;

/// <summary>Shared public presentation metadata. Never business authorization or identity.</summary>
public sealed class WorkspaceNavigationStore(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer, IWorkspaceNavigationRegistry catalog) : IWorkspaceNavigationReader
{
    private static readonly Guid Id = Guid.Parse(WorkspaceNavigation.SingletonId);
    private UiDbContext Context() => new(new DbContextOptionsBuilder<UiDbContext>().UseNpgsql(source, p => p.UseParadeDb())
        .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
    private async Task Require(string operation, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, Id, ct)) throw new UnauthorizedAccessException("Workspace navigation access denied.");
    }
    public async Task<WorkspaceNavigationSnapshot> Read(CancellationToken ct)
    {
        await Require("ReadWorkspaceNavigation", ct);
        return await Effective(ct);
    }
    // Public metadata only; management permissions are not needed to use navigation.
    public async Task<WorkspaceNavigationSnapshot> Effective(CancellationToken ct)
    {
        await using var db = Context();
        var row = await db.WorkspaceNavigation.AsNoTracking().SingleOrDefaultAsync(w => w.Id == Id, ct);
        if (row is null) return new(null, WorkspaceNavigationValidation.Normalize(catalog.Defaults, catalog));
        try { return new(row.Version, WorkspaceNavigationValidation.Parse(row.Payload, row.FormatVersion, catalog)); }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return new(row.Version, WorkspaceNavigationValidation.Normalize(catalog.Defaults, catalog), "Stored navigation is invalid. Code defaults are shown; an administrator must review and explicitly save a replacement.");
        }
    }
    public Task Save(Guid? expectedVersion, WorkspaceDocument document, CancellationToken ct) => SaveDocument(expectedVersion, document, false, ct);

    private async Task<WorkspaceNavigationSnapshot> ReadForEdit(Guid? expectedVersion, CancellationToken ct)
    {
        await Require("ManageWorkspaceNavigation", ct);
        var snapshot = await Read(ct);
        if (snapshot.Version != expectedVersion) throw new DbUpdateConcurrencyException();
        if (snapshot.Diagnostic is not null) throw new InvalidOperationException("Repair the invalid stored navigation before editing workspaces.");
        return snapshot;
    }

    public async Task ReorderWorkspaces(Guid? expectedVersion, IReadOnlyList<Guid> order, CancellationToken ct)
    {
        var snapshot = await ReadForEdit(expectedVersion, ct);
        var workspaces = snapshot.Document.Workspaces.ToDictionary(w => w.Id);
        if (order.Count != workspaces.Count || order.Distinct().Count() != workspaces.Count || order.Any(id => !workspaces.ContainsKey(id)))
            throw new ArgumentException("The order must include every workspace exactly once.");
        await SaveDocument(expectedVersion, snapshot.Document with { Workspaces = order.Select(id => workspaces[id]).ToArray() }, true, ct);
    }

    public async Task SaveWorkspace(Guid? expectedVersion, WorkspaceDefinition workspace, bool create, CancellationToken ct)
    {
        var snapshot = await ReadForEdit(expectedVersion, ct);
        var workspaces = snapshot.Document.Workspaces.ToList();
        var index = workspaces.FindIndex(w => w.Id == workspace.Id);
        if (create && index >= 0) throw new ArgumentException("That workspace ID is already in use.");
        if (!create && index < 0) throw new KeyNotFoundException();
        // Validate the edited workspace strictly, while preserving removed code destinations in other workspaces.
        WorkspaceNavigationValidation.Normalize(new(1, [workspace with { Active = true }]), catalog);
        var selectedRoles = workspace.RoleIds ?? [];
        var others = snapshot.Document.Workspaces.Where(w => w.Id != workspace.Id).Select(w => w with
        { RoleIds = Array.AsReadOnly((w.RoleIds ?? []).Except(selectedRoles, StringComparer.Ordinal).ToArray()) }).ToList();
        others.Insert(create ? others.Count : index, workspace);
        // The aggregate CAS makes edits and moving role bindings atomic, including concurrent detail editors.
        await SaveDocument(expectedVersion, new(1, others), true, ct);
    }

    private async Task SaveDocument(Guid? expectedVersion, WorkspaceDocument document, bool allowUnknown, CancellationToken ct)
    {
        await Require("ManageWorkspaceNavigation", ct);
        var normalized = WorkspaceNavigationValidation.Normalize(document, catalog, allowUnknown);
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid audit actor is required.");
        await using var db = Context();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('ui.workspace-navigation', 0))", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('derp.actor', {actor.ActorId}, true)", ct);
        var row = await db.WorkspaceNavigation.SingleOrDefaultAsync(w => w.Id == Id, ct);
        if (row?.Version != expectedVersion) throw new DbUpdateConcurrencyException();
        if (row is null) { row = new() { Id = Id }; db.WorkspaceNavigation.Add(row); }
        row.FormatVersion = 1;
        row.Payload = JsonSerializer.Serialize(normalized, WorkspaceNavigationValidation.Json);
        db.Entry(row).Property(w => w.Payload).IsModified = db.Entry(row).State != EntityState.Added;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
