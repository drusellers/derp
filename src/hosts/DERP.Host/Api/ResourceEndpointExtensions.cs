using DERP.Abstractions.Resources;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace DERP.Web.Api;

public sealed record ResourcePlatformEndpointMetadata(string Reason);

public static class ResourceEndpointExtensions
{
    /// <summary>The first resource owns this operation; additional IDs are inputs/effects, not write grants.</summary>
    public static RouteHandlerBuilder WithResource(this RouteHandlerBuilder endpoint, string resource, string action,
        string effect, string[]? related = null, string? format = null, string? notes = null) =>
        endpoint.WithMetadata(new ResourceEndpointMetadata(Array.AsReadOnly(new[] { resource }.Concat(related ?? []).ToArray()),
            action, effect, Format: format, Notes: notes));

    public static RouteHandlerBuilder WithProjection(this RouteHandlerBuilder endpoint, string projection, string action)
    {
        var definition = ResourceCatalogDefinitions.Projections.Single(p => p.Id == projection);
        return endpoint.WithMetadata(new ResourceEndpointMetadata(Array.AsReadOnly(definition.DerivedFrom.ToArray()), action, "read", projection));
    }

    public static RouteHandlerBuilder AsPlatformEndpoint(this RouteHandlerBuilder endpoint, string reason) =>
        endpoint.WithMetadata(new ResourcePlatformEndpointMetadata(reason));

    public static IReadOnlyList<ResourceSurfaceBinding> DiscoverResourceSurfaces(this IApiDescriptionGroupCollectionProvider descriptions)
    {
        var resources = ResourceCatalogDefinitions.Resources.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var projections = ResourceCatalogDefinitions.Projections.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var surfaces = new List<ResourceSurfaceBinding>();
        foreach (var api in descriptions.ApiDescriptionGroups.Items.SelectMany(g => g.Items))
        {
            var metadata = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().ToArray();
            if (metadata.Length == 0) continue;
            if (metadata.Length != 1) throw new InvalidOperationException("Conflicting resource endpoint declarations.");
            var binding = metadata[0];
            if (binding.ResourceIds.Count == 0 || binding.ResourceIds.Distinct(StringComparer.Ordinal).Count() != binding.ResourceIds.Count
                || binding.ResourceIds.Any(id => !resources.Contains(id)))
                throw new InvalidOperationException("Endpoint references an unknown or repeated business resource.");
            if (binding.ProjectionId is { } id && (!projections.TryGetValue(id, out var projection)
                || !binding.ResourceIds.SequenceEqual(projection.DerivedFrom, StringComparer.Ordinal) || binding.Effect != "read"))
                throw new InvalidOperationException("Invalid endpoint projection declaration.");
            if (string.IsNullOrWhiteSpace(api.RelativePath) || string.IsNullOrWhiteSpace(api.HttpMethod))
                throw new InvalidOperationException("Resource endpoint requires a discovered route and method.");
            var surface = new ResourceSurface(binding.ActionId, "http", binding.Effect, "local-development",
                "/" + api.RelativePath.TrimStart('/'), binding.Notes ?? "Descriptive interface, not permission or document-state availability. Domain authorization, concurrency and configured antiforgery still apply.",
                api.HttpMethod, binding.Format ?? "json", RelatedResources: Array.AsReadOnly(binding.ResourceIds.Skip(binding.ProjectionId is null ? 1 : 0).ToArray()));
            // Secondary inputs/effects never become write capabilities on those resources.
            surfaces.Add(new(binding.ProjectionId is null ? Array.AsReadOnly(new[] { binding.ResourceIds[0] }) : Array.Empty<string>(), surface, binding.ProjectionId));
        }
        return surfaces.AsReadOnly();
    }
}
