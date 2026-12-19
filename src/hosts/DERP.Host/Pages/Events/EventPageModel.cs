using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.EventManagement;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Events;

public abstract class EventPageModel(ScreenComposer composer, IOperationAuthorizer authorizer, string screen) : PageModel, IEventWorkspaceContext, IEventEntityContext
{
    public EventPageDefinition Definition { get; } = EventScreens.Get(screen);
    public IReadOnlyList<EventPageDefinition> Navigation { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public DateTimeOffset? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTimeOffset? To { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? Id { get; set; }
    [BindProperty(SupportsGet = true)] public Guid DeliveryId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? CorrelationId { get; set; }
    [BindProperty(SupportsGet = true)] public string? EntityType { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? EntityId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncludePayload { get; set; }
    [BindProperty(SupportsGet = true)] public int Limit { get; set; } = 50;
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Module { get; set; }
    [BindProperty(SupportsGet = true)] public EventClassification? Classification { get; set; }
    [BindProperty(SupportsGet = true)] public EventContractStatus? ContractStatus { get; set; }
    Guid IEventWorkspaceContext.DeliveryId => Definition.Screen == EventScreens.Delivery ? DeliveryId : Guid.Empty;
    public Guid EventId => Id ?? Guid.Empty;
    public string? EventType => Definition.Screen == EventScreens.Contract ? Type : null;
    public string? DeliveryStatus => Shows("Status") ? Status : null;
    public string? SubscriptionSearch => Search;
    public EventCatalogQuery CatalogFilter => new(Module, Classification, ContractStatus, Search, Limit, Offset);
    public bool Shows(string field) => Definition.Filters.Contains(field, StringComparer.Ordinal);
    public EventQuery Filter => new(Shows("From") ? From : null, Shows("To") ? To : null, Shows("Type") ? Type : null,
        Shows("CorrelationId") ? CorrelationId : null, Shows("EntityType") ? EntityType : null, Shows("EntityId") ? EntityId : null,
        Shows("Limit") ? Limit : 50, Shows("Offset") ? Offset : 0);
    public string EventEntityType => EntityType ?? "";
    public Guid EventEntityId => EntityId ?? Guid.Empty;
    [TempData] public string? Notice { get; set; }
    public virtual async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        // Page identity comes only from the Razor route, never from tab/view query parameters.
        var allowed = Definition.Filters.Concat(RouteData.Values.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in ModelState.Keys.Where(k => !allowed.Contains(k)).ToArray()) ModelState.Remove(key);
        if (!ModelState.IsValid || Shows("Limit") && Limit is < 1 or > 100 || Shows("Offset") && Offset is < 0 or > 100000) return BadRequest();
        try
        {
            if (!await authorizer.IsAllowed(Definition.Permission, Guid.Empty, ct))
            {
                if (Definition.Screen == EventScreens.Workspace)
                    foreach (var page in EventScreens.Pages.Where(p => p.Navigation && p.Screen != EventScreens.Workspace))
                        if (await authorizer.IsAllowed(page.Permission, Guid.Empty, ct)) return RedirectToPage(page.Page);
                return StatusCode(403);
            }
            if (Definition.Screen == EventScreens.Delivery && DeliveryId == Guid.Empty) return NotFound();
            var navigation = new List<EventPageDefinition>();
            foreach (var page in EventScreens.Pages.Where(p => p.Navigation))
                if (await authorizer.IsAllowed(page.Permission, Guid.Empty, ct)) navigation.Add(page);
            Navigation = navigation.AsReadOnly();
            var placements = Definition.Widgets.Select((widget, order) => new DefaultWidgetPlacement(Definition.Screen, "main", "events." + widget, order)).ToArray();
            var layout = ScreenTabDefinition.Create<IEventWorkspaceContext>(Definition.Screen, "content", Definition.Title, Definition.Permission,
                _ => Guid.Empty, placements: placements);
            HttpContext.Features.Set(await composer.ComposeAsync(Definition.Screen, this, ct, layout));
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException) { return BadRequest(); }
        catch (Npgsql.NpgsqlException) { return StatusCode(503, "Event storage is not ready. Apply reviewed deployment migrations and check connectivity."); }
    }
}
