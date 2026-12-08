using System.Collections.Frozen;
using DERP.Abstractions;
using Microsoft.AspNetCore.WebUtilities;

namespace DERP.Web.UserInterfaceManagement;

public sealed class ScreenTabSelector(ScreenTabRegistry registry, IUiFeatureAvailability features, IOperationAuthorizer authorizer)
{
    public async Task<(SelectedScreenTabs? Tabs, int? Error)> Select(string screen, object model, HttpRequest request, CancellationToken ct)
    {
        var definitions = registry.ForScreen(screen);
        if (definitions.Count == 0) return (null, null);
        var requested = request.Query["tab"];
        if (request.Query.ContainsKey("tab") && (requested.Count != 1 || string.IsNullOrWhiteSpace(requested[0]))) return (null, 400);
        var available = await registry.AvailableAsync(screen, model, features, authorizer, ct);
        var active = available.FirstOrDefault(t => requested.Count == 0 ? t.UsesRoleLayout : t.Key == requested[0]);
        return active is null ? (null, 404) : (new(active, available), null);
    }
    public static string Link(HttpRequest request, string key)
    {
        var query = request.Query.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        query["tab"] = key;
        return QueryHelpers.AddQueryString(request.PathBase.Add(request.Path).ToUriComponent(), query);
    }
}
