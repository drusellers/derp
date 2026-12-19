using DERP.Abstractions.Resources;
using DERP.Web.Api;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace DERP.Web.Pages.Setup;

/// <summary>Reference-only organization. Resource ownership and subsystem membership stay authoritative.</summary>
public static class ApiOrganization
{
    // Projections have source resources, not a primary persisted resource. Declare their inquiry owner
    // explicitly rather than treating the first source, URL prefix or adapter tag as ownership.
    public static IReadOnlyDictionary<string, string> ProjectionOwners { get; } = ResourceCatalogDefinitions.Projections
        .ToDictionary(projection => projection.Id, projection => projection.Owner!, StringComparer.Ordinal).AsReadOnly();

    public static ReferenceOrganization.Placement Place(ApiDescription api, ApiBusinessResourceCatalog catalog)
    {
        var binding = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().LastOrDefault();
        var owner = binding?.ProjectionId is { } projection
            ? ProjectionOwners.GetValueOrDefault(projection)
            : binding?.ResourceIds.FirstOrDefault() is { } resource
                ? catalog.Resources.Single(r => r.Id == resource).Owner : null;
        if (owner is null)
        {
            var platform = api.ActionDescriptor.EndpointMetadata.OfType<ResourcePlatformEndpointMetadata>().Any();
            return new(platform ? "platform" : "hosts", platform ? "Platform" : "Host interfaces", false, ApiModel.Tag(api));
        }
        return ReferenceOrganization.PlaceOwner(owner, "Shared supporting APIs");
    }
}
