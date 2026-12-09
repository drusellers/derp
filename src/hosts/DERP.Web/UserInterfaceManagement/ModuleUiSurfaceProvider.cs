using DERP.Abstractions;
using DERP.Abstractions.Modules;

namespace DERP.Web.UserInterfaceManagement;

/// <summary>Module discovery projects the existing authorized UI registry, never a parallel handwritten UI catalog.</summary>
public sealed class ModuleUiSurfaceProvider(UiCapabilityQueries queries, IOperationAuthorizer authorizer) : IModuleSurfaceProvider
{
    public async Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return new([], ["ui:denied"]);
        var rows = new List<ModuleSurfaceContribution>();
        const int pageSize = 100;
        for (var offset = 0; offset <= 100000; offset += pageSize)
        {
            var page = await queries.ListAsync(new(Module: module.AssemblyName, Limit: pageSize, Offset: offset), ct);
            rows.AddRange(page.Items.Select(item => new ModuleSurfaceContribution(module.AssemblyName, item.Kind,
                item.Key, item.Name, "ui", null, false, Array.AsReadOnly(item.Permissions.ToArray()))));
            if (offset + page.Items.Count >= page.Total) return new(rows.AsReadOnly(), []);
        }
        throw new InvalidOperationException("Module UI surface exceeds the discovery bound.");
    }
}
