using DERP.Abstractions;
using DERP.Abstractions.Events;

namespace DERP.EventManagement;

public sealed record EventCatalogQuery(string? Module = null, EventClassification? Classification = null,
    EventContractStatus? Status = null, string? Search = null, int Limit = 50, int Offset = 0);
public sealed record EventCatalogPage(int Total, int Limit, int Offset, IReadOnlyList<EventContract> Events);

/// <summary>Authorized code-only discovery. Topology is registration metadata, never a claim about actual propagation.</summary>
public sealed class EventCatalog(EventRegistry registry, IOperationAuthorizer authorizer)
{
    public async Task<EventCatalogPage> ListEventTypes(EventCatalogQuery query, CancellationToken ct = default)
    {
        await Require("events.catalog.read", ct);
        if (query.Limit is < 1 or > 100 || query.Offset is < 0 or > 100000 || query.Search?.Length > 200 || query.Module?.Length > 200
            || query.Classification is { } classification && !Enum.IsDefined(classification)
            || query.Status is { } status && !Enum.IsDefined(status)) throw new ArgumentException("Invalid event catalog filters.");
        var module = query.Module is null ? null : registry.Module(query.Module).ModuleId;
        var rows = registry.Contracts.Where(c => (module is null || c.OwnerModule == module)
            && (query.Classification is null || c.Classification == query.Classification)
            && (query.Status is null || c.Status == query.Status)
            && (string.IsNullOrWhiteSpace(query.Search) || c.Type.Contains(query.Search, StringComparison.OrdinalIgnoreCase)
                || c.DisplayName.Contains(query.Search, StringComparison.OrdinalIgnoreCase))).ToArray();
        return new(rows.Length, query.Limit, query.Offset, Array.AsReadOnly(rows.Skip(query.Offset).Take(query.Limit).ToArray()));
    }
    public async Task<EventContract> GetEventType(string type, CancellationToken ct = default)
    {
        await Require("events.catalog.read", ct); return registry.Get(type);
    }
    public async Task<IReadOnlyList<ModuleEventSurface>> ListEventModules(CancellationToken ct = default)
    {
        await Require("events.catalog.read", ct); return registry.Modules();
    }
    public async Task<ModuleEventSurface> GetModuleEvents(string module, CancellationToken ct = default)
    {
        await Require("events.catalog.read", ct); return registry.Module(module);
    }
    public async Task<IReadOnlyList<EventTopologyEdge>> GetEventTopology(CancellationToken ct = default)
    {
        await Require("events.topology.read", ct); return registry.Topology();
    }
    private async Task Require(string permission, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("Event discovery denied.");
    }
}
