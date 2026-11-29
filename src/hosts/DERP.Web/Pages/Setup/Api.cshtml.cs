using DERP.Abstractions.Resources;
using DERP.Web.Api;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ApiModel(IApiDescriptionGroupCollectionProvider descriptions, ResourceCatalog catalog) : PageModel
{
    public IReadOnlyList<IGrouping<string, ApiDescription>> Groups { get; private set; } = [];

    public void OnGet(string? q)
    {
        Search = q?.Trim();
        Groups = descriptions.ApiDescriptionGroups.Items.SelectMany(g => g.Items)
            .Where(a => a.RelativePath is { } path
                && (path.Equals("api", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("api/", StringComparison.OrdinalIgnoreCase)))
            .Where(a => string.IsNullOrEmpty(Search)
                || (a.RelativePath?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || (a.HttpMethod?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || (Summary(a)?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
                || Group(a).Contains(Search, StringComparison.OrdinalIgnoreCase)
                || ResourceLabels(a).Any(r => r.Contains(Search, StringComparison.OrdinalIgnoreCase))
                || (Projection(a)?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(a => a.RelativePath, StringComparer.Ordinal)
            .ThenBy(a => a.HttpMethod, StringComparer.Ordinal)
            .GroupBy(Group)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToArray();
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
    private static string Group(ApiDescription api) =>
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
