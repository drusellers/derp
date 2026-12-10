using DERP.Abstractions.Resources;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace DERP.Web.Api;

/// <summary>Compiled definitions plus actual host routes. Discovery never opens a database or dispatches a command.</summary>
public sealed class ResourceCatalog(IApiDescriptionGroupCollectionProvider descriptions, DERP.Abstractions.Runtime.IRuntimeContext runtime)
{
    private readonly Lazy<ApiBusinessResourceCatalog> current = new(() => Compose(ResourceCatalogDefinitions.Resources,
        ResourceCatalogDefinitions.Projections, ResourceCatalogSurfaces.All
            .Where(binding => binding.Surface.Channel != "ui" || runtime.HasRole("ui"))
            .Concat(descriptions.DiscoverResourceSurfaces())));

    public ApiBusinessResourceCatalog Current => current.Value;

    public static ApiBusinessResourceCatalog Compose(IEnumerable<BusinessResourceDefinition> definitions,
        IEnumerable<ResourceProjectionDefinition> projectionDefinitions, IEnumerable<ResourceSurfaceBinding> bindings)
    {
        var resources = definitions.ToArray();
        var projections = projectionDefinitions.ToArray();
        var surfaces = bindings.ToArray();
        var ids = resources.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var projectionIds = projections.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        if (resources.Length != ids.Count || projections.Length != projectionIds.Count || ids.Overlaps(projectionIds))
            throw new InvalidOperationException("Resource and projection identifiers must be unique.");
        void References(IEnumerable<string> references)
        {
            var values = references.ToArray();
            if (values.Distinct(StringComparer.Ordinal).Count() != values.Length || values.Any(id => !ids.Contains(id)))
                throw new InvalidOperationException("Unknown or repeated resource reference.");
        }
        foreach (var resource in resources)
        {
            Identifier(resource.Id);
            if (!Enum.IsDefined(resource.DataClass) || string.IsNullOrWhiteSpace(resource.Owner)
                || string.IsNullOrWhiteSpace(resource.Name) || string.IsNullOrWhiteSpace(resource.Description)
                || string.IsNullOrWhiteSpace(resource.Identity) || string.IsNullOrWhiteSpace(resource.Caveats)
                || resource.Surfaces.Count != 0)
                throw new InvalidOperationException("Invalid resource definition; surfaces must come from adapter bindings.");
            References(resource.RelatedResources);
            if (resource.ParentResource is { } parent) References([parent]);
        }
        var parents = resources.ToDictionary(r => r.Id, r => r.ParentResource, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (string? next = id; next is not null; next = parents[next])
                if (!seen.Add(next)) throw new InvalidOperationException("Resource parent cycle.");
        }
        foreach (var projection in projections)
        {
            Identifier(projection.Id);
            if (projection.DerivedFrom.Count == 0 || string.IsNullOrWhiteSpace(projection.Name)
                || string.IsNullOrWhiteSpace(projection.Caveats) || projection.Surfaces.Count != 0)
                throw new InvalidOperationException("Projection requires explicit source resources and adapter bindings.");
            References(projection.DerivedFrom);
        }
        var declarations = new HashSet<string>(StringComparer.Ordinal);
        var httpEndpoints = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in surfaces)
        {
            References(binding.ResourceIds);
            var surface = binding.Surface;
            Identifier(surface.ActionId);
            if (surface.Channel is not ("http" or "cli" or "ui" or "data-loader") || surface.Effect is not ("read" or "write")
                || surface.AccessContext is not ("local-development" or "trusted-local-admin")
                || string.IsNullOrWhiteSpace(surface.Invocation) || string.IsNullOrWhiteSpace(surface.Notes))
                throw new InvalidOperationException("Invalid resource surface.");
            if (binding.ProjectionId is { } projectionId)
            {
                if (!projectionIds.Contains(projectionId) || binding.ResourceIds.Count != 0 || surface.Effect != "read")
                    throw new InvalidOperationException("Projection surfaces must be read-only and refer to a known projection.");
            }
            else if (binding.ResourceIds.Count == 0) throw new InvalidOperationException("Surface requires a resource.");
            References(surface.RelatedResources ?? []);
            if (surface.Channel == "http")
            {
                if (surface.HttpMethod is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE")
                    || !surface.Invocation.StartsWith("/api/", StringComparison.Ordinal)
                    || surface.HttpMethod == "GET" && surface.Effect != "read"
                    || !httpEndpoints.Add(surface.HttpMethod + " " + surface.Invocation))
                    throw new InvalidOperationException("Conflicting or invalid HTTP surface.");
            }
            else if (surface.HttpMethod is not null) throw new InvalidOperationException("Only HTTP surfaces declare HTTP methods.");
            if (surface.Channel == "ui" && (surface.Effect != "read" || !surface.Invocation.StartsWith('/')))
                throw new InvalidOperationException("UI surfaces describe navigation, not machine-callable writes.");
            if (surface.Fields is { } fields && (fields.Count == 0 || fields.Distinct(StringComparer.Ordinal).Count() != fields.Count))
                throw new InvalidOperationException("Invalid supported-field declaration.");
            foreach (var target in binding.ProjectionId is { } p ? new[] { p } : binding.ResourceIds)
                if (!declarations.Add(string.Join('|', target, surface.Channel, surface.ActionId, surface.HttpMethod, surface.Invocation)))
                    throw new InvalidOperationException("Duplicate or conflicting surface declaration.");
        }
        IReadOnlyList<ResourceSurface> For(string id, bool projection) => Freeze(surfaces
            .Where(b => projection ? b.ProjectionId == id : b.ResourceIds.Contains(id, StringComparer.Ordinal))
            .Select(b => b.Surface with
            {
                Fields = b.Surface.Fields is { } fields ? Freeze(fields) : null,
                RelatedResources = b.Surface.RelatedResources is { } related ? Freeze(related.Order(StringComparer.Ordinal)) : null
            }).OrderBy(s => s.Channel, StringComparer.Ordinal).ThenBy(s => s.ActionId, StringComparer.Ordinal)
            .ThenBy(s => s.Invocation, StringComparer.Ordinal).ThenBy(s => s.HttpMethod, StringComparer.Ordinal));
        return new("1", "All implemented business resources; infrastructure exclusions documented.",
            "Capabilities describe implemented interfaces, not permissions, runtime readiness or current document-state availability. UI surfaces are navigation only. This local learning host has no production login.",
            Freeze(new[]
            {
                "Health, log-level administration, antiforgery and discovery endpoints are platform interfaces, not business resources.",
                "Migration history, technical synchronization state and concurrency fences are excluded; exclusions are checked against owner-controlled EF models.",
                "No credential values, company records, generic CRUD, new import adapters or company-wide backup/restore contract are exposed."
            }),
            Freeze(resources.OrderBy(r => r.Id, StringComparer.Ordinal).Select(r => r with
            {
                RelatedResources = Freeze(r.RelatedResources.Order(StringComparer.Ordinal)), Surfaces = For(r.Id, false)
            })),
            Freeze(projections.OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => p with
            {
                DerivedFrom = Freeze(p.DerivedFrom.Order(StringComparer.Ordinal)), Surfaces = For(p.Id, true)
            })));
    }

    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    private static void Identifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 120 || !char.IsAsciiLetterOrDigit(value[0])
            || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')))
            throw new InvalidOperationException("Invalid stable metadata identifier.");
    }
}
