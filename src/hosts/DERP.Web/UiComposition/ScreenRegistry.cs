using System.Reflection;
using DERP.Web.TagHelpers;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.UiComposition;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class ScreenTemplateAttribute(EntityScreenTemplate template) : Attribute
{
    public EntityScreenTemplate Template { get; } = template;
}

public sealed record RegisteredScreen(string Id, string Name, string Technology, string Template,
    string? CompositionKey, bool Configurable, IReadOnlyList<string> Routes, string? CollectionPage)
{
    public string Key => CompositionKey ?? Id.Replace("page:/Pages/", "pages.", StringComparison.Ordinal).Replace("page:/", "pages.", StringComparison.Ordinal)
        .Replace(".cshtml", "", StringComparison.Ordinal).Replace('/', '.').Replace(':', '.').ToLowerInvariant();
}

/// <summary>All routed UI pages/actions, not a widget registry or authorization catalog.
/// Aliases belong to one screen. Reads descriptors only; never executes pages or business queries.</summary>
public sealed class ScreenRegistry(IActionDescriptorCollectionProvider actions, RecordScreenCatalog records)
{
    public IReadOnlyList<RegisteredScreen> All()
    {
        var rows = new List<(string Id, string Name, string Technology, string Template, string? Key, string Route)>();
        foreach (var action in actions.ActionDescriptors.Items)
        {
            var route = action.AttributeRouteInfo?.Template;
            if (route is null) continue;
            string id, name, technology;
            ScreenTemplateAttribute? template;
            ScreenAttribute? composition;
            if (action is PageActionDescriptor page)
            {
                id = "page:" + page.RelativePath;
                name = page.ViewEnginePath;
                technology = "Razor Page";
                // Page model types are available on compiled descriptors. Endpoint metadata also
                // supports application-model conventions without relying on route-name guesses.
                var type = (page as CompiledPageActionDescriptor)?.ModelTypeInfo;
                template = type?.GetCustomAttribute<ScreenTemplateAttribute>();
                composition = type?.GetCustomAttribute<ScreenAttribute>();
            }
            else if (action is ControllerActionDescriptor controller
                && !controller.ControllerTypeInfo.IsDefined(typeof(Microsoft.AspNetCore.Mvc.ApiControllerAttribute), true)
                && !route.TrimStart('/').StartsWith("api/", StringComparison.OrdinalIgnoreCase)
                && (action.ActionConstraints?.OfType<HttpMethodActionConstraint>().All(c => c.HttpMethods.Contains("GET")) ?? true))
            {
                id = "mvc:" + controller.ControllerName + "." + controller.ActionName;
                name = controller.ControllerName + " / " + controller.ActionName;
                technology = "MVC Razor view";
                template = controller.MethodInfo.GetCustomAttribute<ScreenTemplateAttribute>()
                    ?? controller.ControllerTypeInfo.GetCustomAttribute<ScreenTemplateAttribute>();
                composition = controller.MethodInfo.GetCustomAttribute<ScreenAttribute>()
                    ?? controller.ControllerTypeInfo.GetCustomAttribute<ScreenAttribute>();
            }
            else continue;
            template ??= action.EndpointMetadata.OfType<ScreenTemplateAttribute>().LastOrDefault();
            composition ??= action.EndpointMetadata.OfType<ScreenAttribute>().LastOrDefault();
            rows.Add((id, name, technology, template?.Template.ToString() ?? "Not declared", composition?.Key,
                "/" + route.TrimStart('/')));
        }
        return rows.GroupBy(r => r.Id, StringComparer.Ordinal).Select(group =>
        {
            var row = group.First();
            var record = records.Find(row.Key);
            return new RegisteredScreen(row.Id, record?.Name ?? row.Name, row.Technology, row.Template,
                row.Key, record is not null, group.Select(r => r.Route).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                record?.CollectionPage);
        }).OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
    }
}
