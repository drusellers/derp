using Microsoft.AspNetCore.Routing;

namespace DERP.Web.UserInterfaceManagement;

public sealed class ScreenRouteAdapter(LinkGenerator links, IHttpContextAccessor http) : IScreenRouteAdapter
{
    public string Generate(NavigationTarget target, IReadOnlyDictionary<string, object?> values)
    {
        var pathBase = http.HttpContext?.Request.PathBase ?? default;
        var routeValues = new RouteValueDictionary(values.ToDictionary(p => p.Key, p => p.Value));
        var url = target switch
        {
            PageTarget page => links.GetPathByPage(page.Page, handler: null, values: routeValues, pathBase: pathBase),
            NamedRouteTarget route => links.GetPathByName(route.Name, routeValues, pathBase: pathBase),
            _ => null
        };
        if (url is null || !url.StartsWith('/') || url.StartsWith("//", StringComparison.Ordinal))
            throw new InvalidOperationException("Registered screen route could not be generated.");
        return url;
    }
}
