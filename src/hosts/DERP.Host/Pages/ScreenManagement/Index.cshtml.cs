using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.ScreenManagement;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class IndexModel(IOperationAuthorizer authorizer, ScreenRegistry registry) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public string? ViewKind { get; set; }
    [BindProperty(SupportsGet = true)] public string? Technology { get; set; }
    [BindProperty(SupportsGet = true)] public int RegistryPage { get; set; } = 1;
    // Preserve existing bookmarks while making screen identity part of the canonical route.
    [BindProperty(SupportsGet = true, Name = "screen")] public string? LegacyScreen { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid? Layout { get; set; }
    public IReadOnlyList<RegisteredScreen> Screens { get; private set; } = [];
    public IReadOnlyList<string> Technologies { get; private set; } = [];
    public int TotalScreens { get; private set; }
    public int MatchingScreens { get; private set; }
    public bool MoreScreens => RegistryPage * 50 < MatchingScreens;

    public IActionResult OnPost() => StatusCode(405);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        if (!ModelState.IsValid || RegistryPage is < 1 or > 100000 || PageNumber is < 1 or > 100000 || Search?.Length > 200) return BadRequest();
        var all = registry.All();
        if (LegacyScreen is not null)
        {
            var legacy = registry.Find(LegacyScreen);
            if (legacy is null) return NotFound();
            return RedirectToPage("./Details", new { ScreenKey = legacy.Key, PageNumber, Layout });
        }
        TotalScreens = all.Count;
        Technologies = all.Select(s => s.Technology).Distinct().Order(StringComparer.Ordinal).ToArray();
        var text = Search?.Trim();
        var matches = all
            .Where(s => ViewKind is null || string.Equals(ViewKind, s.Configurable ? "Configurable" : "Static", StringComparison.OrdinalIgnoreCase))
            .Where(s => Technology is null || string.Equals(Technology, s.Technology, StringComparison.OrdinalIgnoreCase))
            .Where(s => string.IsNullOrEmpty(text)
                || new[] { s.Id, s.Key, s.InventoryKey, s.Name, s.Technology, s.Template, s.Configurable ? "Configurable" : "Static" }
                    .Concat(s.Routes).Any(value => value.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        MatchingScreens = matches.Length;
        Screens = matches.Skip((RegistryPage - 1) * 50).Take(50).ToArray();
        return Page();
    }
}
