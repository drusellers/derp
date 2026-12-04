using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Data;
using DERP.Abstractions;

namespace DERP.UI;

public sealed class WorkspaceNavigation : Entity<Guid>
{
    public const string SingletonId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
    public int FormatVersion { get; set; } = 1;
    public string Payload { get; set; } = "{}";
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkspaceGroup(string Name, IReadOnlyList<string> Destinations);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkspaceDefinition(Guid Id, string Name, bool Active, IReadOnlyList<WorkspaceGroup> Groups,
    IReadOnlyList<string>? RoleIds = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkspaceDocument(int FormatVersion, IReadOnlyList<WorkspaceDefinition> Workspaces);
public sealed record WorkspaceNavigationSnapshot(Guid? Version, WorkspaceDocument Document, string? Diagnostic = null);
public interface IWorkspaceNavigationReader
{
    Task<WorkspaceNavigationSnapshot> Effective(CancellationToken ct);
}
public interface IWorkspaceNavigationCatalog
{
    bool Contains(string destinationId);
    WorkspaceDocument Defaults { get; }
}

public static class WorkspaceNavigationValidation
{
    public const int MaximumBytes = 256 * 1024;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 12
    };
    public static WorkspaceDocument Normalize(WorkspaceDocument document, IWorkspaceNavigationCatalog catalog, bool allowUnknown = false)
    {
        if (document is null || document.FormatVersion != 1 || document.Workspaces is not { Count: >= 1 and <= 32 }
            || document.Workspaces.Any(w => w is null) || !document.Workspaces.Any(w => w.Active))
            throw new ArgumentException("Use format version 1 and 1–32 workspaces, with at least one active workspace.");
        if (document.Workspaces.Any(w => w.Id == Guid.Empty) || document.Workspaces.Select(w => w.Id).Distinct().Count() != document.Workspaces.Count)
            throw new ArgumentException("Workspace IDs must be nonempty and unique.");
        string Name(string? name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200) throw new ArgumentException("Names require 1–200 characters.");
            return name.Trim();
        }
        var workspaces = document.Workspaces.Select(w =>
        {
            if (w.Groups is null || w.Groups.Count > 12 || w.Groups.Any(g => g is null || g.Destinations is null))
                throw new ArgumentException("A workspace supports up to 12 groups.");
            var ids = w.Groups.SelectMany(g => g.Destinations).ToArray();
            if (ids.Length > 64 || ids.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 80 || !System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9-]*$"))
                || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new ArgumentException("Use at most 64 unique catalog destination IDs per workspace.");
            if (!allowUnknown && ids.Any(id => !catalog.Contains(id))) throw new ArgumentException("Remove unknown destinations before saving.");
            var roles = w.RoleIds ?? [];
            if (roles.Count > ErpRoles.All.Count || roles.Distinct(StringComparer.Ordinal).Count() != roles.Count
                || roles.Any(id => !ErpRoles.All.Any(r => r.Id == id)))
                throw new ArgumentException("Choose unique, known Work as roles.");
            return new WorkspaceDefinition(w.Id, Name(w.Name), w.Active, Array.AsReadOnly(w.Groups.Select(g =>
                new WorkspaceGroup(Name(g.Name), Array.AsReadOnly(g.Destinations.ToArray()))).ToArray()), Array.AsReadOnly(roles.ToArray()));
        }).ToArray();
        if (workspaces.Select(w => w.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != workspaces.Length)
            throw new ArgumentException("Workspace names must be unique.");
        var roleIds = workspaces.SelectMany(w => w.RoleIds!).ToArray();
        if (roleIds.Distinct(StringComparer.Ordinal).Count() != roleIds.Length)
            throw new ArgumentException("Each Work as role can be bound to only one workspace.");
        var result = new WorkspaceDocument(1, Array.AsReadOnly(workspaces));
        if (Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(result, Json)) > MaximumBytes)
            throw new ArgumentException("Workspace configuration must fit 256 KiB.");
        return result;
    }
    public static WorkspaceDocument Parse(string payload, int version, IWorkspaceNavigationCatalog catalog)
    {
        if (version != 1 || Encoding.UTF8.GetByteCount(payload) > MaximumBytes) throw new ArgumentException("Unsupported or oversized workspace configuration.");
        var document = JsonSerializer.Deserialize<WorkspaceDocument>(payload, Json) ?? throw new ArgumentException("Workspace configuration is missing.");
        return Normalize(document, catalog, allowUnknown: true);
    }
}
