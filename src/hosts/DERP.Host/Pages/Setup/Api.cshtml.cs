using DERP.Abstractions.Resources;
using DERP.Web.Api;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ApiModel(IApiDescriptionGroupCollectionProvider descriptions, ResourceCatalog catalog) : PageModel
{
    public IReadOnlyList<ReferenceOrganization.Section<ApiDescription>> Sections { get; private set; } = [];

    public void OnGet(string? q)
    {
        Search = q?.Trim();
        var entries = descriptions.ApiDescriptionGroups.Items.SelectMany(group => group.Items)
            .Where(api => api.RelativePath is { } path
                && (path.Equals("api", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("api/", StringComparison.OrdinalIgnoreCase)))
            .Select(api => new { Api = api, Placement = ApiOrganization.Place(api, catalog.Current) })
            .Where(entry => string.IsNullOrEmpty(Search)
                || (entry.Api.RelativePath?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || (entry.Api.HttpMethod?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || (Summary(entry.Api)?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || Tag(entry.Api).Contains(Search, StringComparison.OrdinalIgnoreCase)
                || entry.Placement.Matches(Search)
                || ResourceLabels(entry.Api).Any(resource => resource.Contains(Search, StringComparison.OrdinalIgnoreCase))
                || (Projection(entry.Api)?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(entry => entry.Api.RelativePath, StringComparer.Ordinal)
            .ThenBy(entry => entry.Api.HttpMethod, StringComparer.Ordinal)
            .Select(entry => (entry.Api, entry.Placement));
        Sections = ReferenceOrganization.Group(entries);
    }

    public string? Search { get; private set; }
    public IReadOnlyList<string> ResourceLabels(ApiDescription api)
    {
        var ids = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().LastOrDefault()?.ResourceIds ?? [];
        return catalog.Current.Resources.Where(r => ids.Contains(r.Id, StringComparer.Ordinal))
            .Select(r => $"{r.Name} ({r.Id}) · {ClassName(r.DataClass)}").ToArray();
    }
    public string? Projection(ApiDescription api)
    {
        var id = api.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().LastOrDefault()?.ProjectionId;
        return id is null ? null : catalog.Current.Projections.Single(p => p.Id == id).Name + " (" + id + ")";
    }
    public static string ClassName(DataClass kind) => kind switch
    {
        DataClass.Configuration => "configuration", DataClass.Master => "master", DataClass.Transaction => "transaction",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    public static string? Summary(ApiDescription api) =>
        api.ActionDescriptor.EndpointMetadata.OfType<IEndpointSummaryMetadata>().LastOrDefault()?.Summary;
    public static string? Description(ApiDescription api) =>
        api.ActionDescriptor.EndpointMetadata.OfType<IEndpointDescriptionMetadata>().LastOrDefault()?.Description;
    public static string Tag(ApiDescription api) =>
        api.ActionDescriptor.EndpointMetadata.OfType<ITagsMetadata>().LastOrDefault()?.Tags.FirstOrDefault()
        ?? "Other API endpoints";

    public static string TypeName(Type? type)
    {
        if (type is null || type == typeof(void)) return "Not declared";
        if (Nullable.GetUnderlyingType(type) is { } underlying) return TypeName(underlying) + "?";
        if (type.IsArray) return TypeName(type.GetElementType()) + "[]";
        if (!type.IsGenericType) return type.Name;
        return type.Name.Split('`')[0] + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
    }
}
