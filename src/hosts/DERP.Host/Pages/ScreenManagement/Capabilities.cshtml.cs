using DERP.Web.Pages.Settings;
using System.Text.Json;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.ScreenManagement;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class CapabilitiesModel(UiCapabilityQueries queries, ScreenAddressResolver resolver) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public string? Key { get; set; }
    [BindProperty(SupportsGet = true)] public string? Module { get; set; }
    [BindProperty(SupportsGet = true)] public string? Context { get; set; }
    [BindProperty(SupportsGet = true)] public UiAdoption? Adoption { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty] public string AddressScreen { get; set; } = SettingsScreens.SalesPosting;
    [BindProperty] public string AddressContext { get; set; } = "{}";
    [BindProperty] public string? AddressTab { get; set; }
    public UiCapabilitySnapshot Snapshot { get; private set; } = new("1", 0, 50, 0, []);
    public UiCapabilitySummary? Selected { get; private set; }
    public ScreenAddressResult? Resolved { get; private set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { await Load(ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException) { return BadRequest(); }
    }
    public async Task<IActionResult> OnPostResolveAsync(CancellationToken ct)
    {
        try
        {
            // Authorize inspection before parsing or showing any definitions.
            await Load(ct);
            if (!ModelState.IsValid) return Page();
            if (AddressContext.Length > 2048) throw new ArgumentException("Context must be at most 2048 characters.");
            using var json = JsonDocument.Parse(AddressContext, new JsonDocumentOptions { MaxDepth = 8 });
            Resolved = await resolver.ResolveAsync(new(AddressScreen, json.RootElement, string.IsNullOrWhiteSpace(AddressTab) ? null : AddressTab), ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { ModelState.AddModelError("", "Screen, resource or tab is unavailable."); return Page(); }
        catch (JsonException) { ModelState.AddModelError(nameof(AddressContext), "Use a JSON object with the declared context identifiers."); return Page(); }
        catch (ArgumentException ex) { ModelState.AddModelError("", ex.Message); return Page(); }
    }
    private async Task Load(CancellationToken ct)
    {
        Snapshot = await queries.ListAsync(new(Search, Kind, Module, Context, Adoption, 50, Offset), ct);
        if (!ModelState.IsValid) throw new ArgumentException("Invalid explorer parameters.");
        if (Key is not null) Selected = await queries.GetAsync(Kind ?? throw new ArgumentException("Select a kind."), Key, ct);
    }
}
