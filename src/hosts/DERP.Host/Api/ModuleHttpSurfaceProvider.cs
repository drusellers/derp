using DERP.Abstractions.Modules;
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
            var bindings = api.ActionDescriptor.EndpointMetadata.OfType<ModuleOperationAdapterMetadata>().ToArray();
            if (bindings.Length == 0)
            {
                var resourceBinding = api.ActionDescriptor.EndpointMetadata.OfType<DERP.Abstractions.Resources.ResourceEndpointMetadata>().SingleOrDefault();
                if (resourceBinding is null) continue;
                var owner = resourceBinding.ProjectionId is { } projection
                    ? resources.Current.Projections.Single(p => p.Id == projection).Owner
                    : resources.Current.Resources.Single(r => r.Id == resourceBinding.ResourceIds[0]).Owner;
                if (owner is null || !owner.Split('/', StringSplitOptions.TrimEntries).Contains(module.AssemblyName, StringComparer.Ordinal)) continue;
                var invocation = api.HttpMethod + " /" + api.RelativePath;
                surfaces.Add(new(module.AssemblyName, resourceBinding.Effect == "write" ? "command" : "query",
                    "http:" + invocation, resourceBinding.ActionId, "http", invocation, true, [])
                {
                    Origin = "transport", Effect = resourceBinding.Effect,
                    Resources = Array.AsReadOnly(resourceBinding.ResourceIds.ToArray()),
                    RequestContracts = api.ParameterDescriptions.Where(p => p.Source?.IsFromRequest == true)
                        .ToDictionary(p => p.Name, p => p.Type.FullName ?? p.Type.Name, StringComparer.Ordinal).AsReadOnly()
                });
                continue;
            }
            if (bindings.Length != 1) throw new InvalidOperationException("Conflicting module endpoint declarations.");
            var binding = bindings[0];
            if (binding.Owner != module.AssemblyName) continue;
            var operation = module.Operations.SingleOrDefault(o => o.Id == binding.OperationId)
                ?? throw new InvalidOperationException("Endpoint references an undeclared module operation.");
            if (string.IsNullOrWhiteSpace(api.RelativePath) || string.IsNullOrWhiteSpace(api.HttpMethod))
                throw new InvalidOperationException("Module endpoint requires an actual route and method.");
            surfaces.Add(new(module.AssemblyName, "operation", operation.Id + ":" + api.HttpMethod + ":" + api.RelativePath,
                operation.Name, "http", api.HttpMethod + " /" + api.RelativePath, true, operation.Permissions, operation.Id));
        }
        return Task.FromResult(new ModuleSurfaceSet(surfaces.AsReadOnly(), []));
    }
}
