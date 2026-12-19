using DERP.Abstractions;
using DERP.Abstractions.Modules;

namespace DERP.ModuleManagement;

public sealed record ModuleQuery(string? Category = null, string? Subsystem = null, string? Search = null,
    int Limit = 50, int Offset = 0);
public sealed record ModulePage(int Total, int Limit, int Offset, IReadOnlyList<ModuleDefinition> Modules);
public sealed record CapabilityReferenceQuery(string? Module = null);

/// <summary>Shared authorized definition inspection; not business execution or readiness verification.</summary>
public sealed class ModuleQueries(ModuleRegistry registry, IOperationAuthorizer authorizer,
    IEnumerable<IModuleSurfaceProvider>? providers = null)
{
    public const string ReadPermission = "modules.catalog.read";
    public async Task<ModulePage> ListModules(ModuleQuery query, CancellationToken ct = default)
    {
        await Require(ct);
        if (query.Limit is < 1 or > 100 || query.Offset is < 0 or > 100000 || query.Search?.Length > 200
            || query.Category?.Length > 120 || query.Subsystem?.Length > 120) throw new ArgumentException("Invalid module query bounds.");
        var matches = registry.All.Where(m => (query.Category is null || m.Category == query.Category)
            && (query.Subsystem is null || m.Subsystem?.Key == query.Subsystem)
            && (string.IsNullOrWhiteSpace(query.Search) || new[] { m.QualifiedKey, m.Name, m.Description, m.AssemblyName }
                .Any(v => v.Contains(query.Search, StringComparison.OrdinalIgnoreCase)))).ToArray();
        return new(matches.Length, query.Limit, query.Offset, Array.AsReadOnly(matches.Skip(query.Offset).Take(query.Limit).ToArray()));
    }
    public async Task<ModuleDefinition> GetModule(string key, CancellationToken ct = default)
    {
        await Require(ct); ValidateKey(key); return registry.Get(key);
    }
    public async Task<CapabilityReference> GetCapabilityReference(CapabilityReferenceQuery query, CancellationToken ct = default)
    {
        await Require(ct);
        ct.ThrowIfCancellationRequested();
        if (query.Module is not { } key) return CapabilityReferenceProjection.Build(registry, null);
        ValidateKey(key);
        return CapabilityReferenceProjection.Build(registry, registry.Get(key));
    }

    public async Task<ModuleSurfaceSnapshot> GetModuleSurface(string key, CancellationToken ct = default)
    {
        await Require(ct); ValidateKey(key);
        var snapshot = registry.Surface(key);
        var surfaces = snapshot.Surfaces.ToList();
        var unavailable = new List<string>();
        var assessed = new HashSet<ModuleInterface>();
        foreach (var provider in providers ?? [])
        {
            var contribution = await provider.GetSurfaces(snapshot.Module, ct);
            if (contribution.Surfaces.Any(s => s.Owner != snapshot.Module.AssemblyName
                || s.OperationId is { } id && !snapshot.Module.Operations.Any(o => o.Id == id)
                || s.Executable && ((s.OperationId is null && s.Origin != "transport") || string.IsNullOrWhiteSpace(s.Invocation))
                || s.Origin == "transport" && s.Channel is not ("cli" or "http" or "mcp" or "ui")
                || s.BindingVerified && (!s.Executable || s.OperationId is null || s.Origin != "transport")
                || s.CoverageLimit is not null && (!s.BindingVerified || string.IsNullOrWhiteSpace(s.CoverageLimit))
                || s.UiAction is not null && (!s.BindingVerified || s.Channel != "ui")))
                throw new InvalidOperationException("Host surfaces must reference their owner's registered operations; discovery never executes them.");
            surfaces.AddRange(contribution.Surfaces.Select(ModuleRegistry.FreezeSurface));
            unavailable.AddRange(contribution.UnavailableChannels);
            assessed.UnionWith(contribution.AssessedInterfaces);
        }
        if (surfaces.Select(s => $"{s.Kind}|{s.Id}|{s.Channel}").Distinct(StringComparer.Ordinal).Count() != surfaces.Count)
            throw new InvalidOperationException("Duplicate host surface contribution.");
        var operationCapabilities = snapshot.Module.Operations.ToDictionary(o => o.Id, o => o.BusinessCapabilityId, StringComparer.Ordinal);
        var projected = Array.AsReadOnly(surfaces.OrderBy(s => s.Kind, StringComparer.Ordinal).ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(s => s with { BusinessCapabilityId = s.OperationId is { } id ? operationCapabilities[id] : null }).ToArray());
        var unavailableChannels = Array.AsReadOnly(unavailable.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
        return snapshot with
        {
            Surfaces = projected, UnavailableChannels = unavailableChannels,
            InterfaceCoverage = ModuleInterfaceCoverageProjection.Build(snapshot.Module, projected, assessed, unavailableChannels),
            CapabilityReference = CapabilityReferenceProjection.Build(registry, snapshot.Module)
        };
    }
    public async Task<ModuleOperationSchemas> GetOperationSchemas(ModuleOperationAddress address, CancellationToken ct = default)
    {
        await Require(ct); ValidateKey(address.ModuleKey);
        if (string.IsNullOrWhiteSpace(address.OperationId) || address.OperationId.Length > 200)
            throw new ArgumentException("Invalid module operation identity.");
        var module = registry.Get(address.ModuleKey);
        var operation = module.Operations.SingleOrDefault(o => o.Id == address.OperationId)
            ?? throw new KeyNotFoundException("Module operation not found.");
        return new(module.QualifiedKey, operation.Id, ModuleSchemas.Request(operation), ModuleSchemas.Export(operation.ResultType));
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200) throw new ArgumentException("Invalid module key.");
    }
    private async Task Require(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(ReadPermission, Guid.Empty, ct)) throw new UnauthorizedAccessException("Module inspection denied.");
    }
}
