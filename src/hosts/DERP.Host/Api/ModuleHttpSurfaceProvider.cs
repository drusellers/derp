using DERP.Abstractions.Modules;
using DERP.Abstractions.Resources;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace DERP.Web.Api;

/// <summary>Invocation routes/methods come from actual endpoint descriptions, never a duplicated route list.</summary>
public sealed class ModuleHttpSurfaceProvider(IApiDescriptionGroupCollectionProvider descriptions, ResourceCatalog resources) : IModuleSurfaceProvider
{
    public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var surfaces = new List<ModuleSurfaceContribution>();
        foreach (var api in descriptions.ApiDescriptionGroups.Items.SelectMany(g => g.Items))
        {
            var binding = api.ActionDescriptor.EndpointMetadata.OfType<ModuleOperationAdapterMetadata>().SingleOrDefault();
            var resource = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().SingleOrDefault();
            ModuleOperationDefinition? operation = null;
            if (binding?.Owner == module.AssemblyName)
            {
                operation = module.Operations.SingleOrDefault(o => o.Id == binding.OperationId)
                    ?? throw new InvalidOperationException("Endpoint references an undeclared module operation.");
            }
            else
            {
                if (resource is null) continue;
                var owner = resource.ProjectionId is { } projection
                    ? resources.Current.Projections.Single(p => p.Id == projection).Owner
                    : resources.Current.Resources.Single(r => r.Id == resource.ResourceIds[0]).Owner;
                if (owner is null || !owner.Split('/', StringSplitOptions.TrimEntries).Contains(module.AssemblyName, StringComparer.Ordinal)) continue;
            }
            if (string.IsNullOrWhiteSpace(api.RelativePath) || string.IsNullOrWhiteSpace(api.HttpMethod))
                throw new InvalidOperationException("Module endpoint requires an actual route and method.");
            var invocation = api.HttpMethod + " /" + api.RelativePath;
            var effect = resource?.Effect ?? (operation?.Kind == ModuleOperationKind.Query ? "read" : "write");
            // Keep existing resource surface IDs and ownership even when another module owns execution.
            var id = resource is not null ? "http:" + invocation : operation!.Id + ":" + api.HttpMethod + ":" + api.RelativePath;
            surfaces.Add(new(module.AssemblyName, resource is null ? "operation" : effect == "write" ? "command" : "query",
                id, resource?.ActionId ?? operation!.Name, "http", invocation, true, operation?.Permissions ?? [], operation?.Id)
            {
                Origin = "transport", Effect = effect, BindingVerified = operation is not null,
                CoverageLimit = operation is not null ? binding?.CoverageLimit : null,
                Resources = Array.AsReadOnly(resource?.ResourceIds.ToArray() ?? []),
                RequestContracts = api.ParameterDescriptions.Where(p => p.Source?.IsFromRequest == true)
                    .ToDictionary(p => p.Name, p => p.Type.FullName ?? p.Type.Name, StringComparer.Ordinal).AsReadOnly()
            });
        }
        return Task.FromResult(new ModuleSurfaceSet(surfaces.AsReadOnly(), []) { AssessedInterfaces = [ModuleInterface.Http] });
    }
}
