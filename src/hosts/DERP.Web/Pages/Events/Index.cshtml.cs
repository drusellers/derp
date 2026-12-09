using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.Workspace)]
public sealed class IndexModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.Workspace)
{
    public override Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        // Old bookmarks redirect to real pages; they never render alternate content at /events.
        var legacy = Request.Query["tab"].ToString();
        if (legacy.Length == 0) return base.OnGetAsync(ct);
        var page = legacy switch
        {
            "summary" => "/Events/Index", "catalog" => Type is null ? "/Events/Catalog" : "/Events/Contract", "modules" => "/Events/Modules",
            "topology" => "/Events/Topology", "recent" => "/Events/Explorer", "detail" => "/Events/Detail", "trace" => "/Events/Trace",
            "subscriptions" => "/Events/Subscriptions", "deliveries" => DeliveryId == Guid.Empty ? "/Events/Deliveries" : "/Events/Delivery",
            "dead-letters" => "/Events/DeadLetters", "entity-history" => "/Events/Entities", _ => null
        };
        if (page is null) return Task.FromResult<IActionResult>(NotFound());
        if ((page is "/Events/Detail" or "/Events/Trace") && EventId == Guid.Empty) page = "/Events/Explorer";
        var definition = EventScreens.Pages.Single(p => p.Page == page);
        var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
        foreach (var field in definition.Filters)
            if (Request.Query.TryGetValue(field, out var value)) values[field] = value.ToString();
        if (page is "/Events/Detail" or "/Events/Trace") values["id"] = EventId;
        if (page == "/Events/Contract") values["type"] = Type;
        if (page == "/Events/Delivery") values["deliveryId"] = DeliveryId;
        return Task.FromResult<IActionResult>(RedirectToPage(page, values));
    }
}
