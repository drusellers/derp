using DERP.Abstractions;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class OpenWorkModel(OpenWorkQuery work) : PageModel
{
    public ErpRole Role { get; private set; } = ErpRoles.Get("sales");

    public IReadOnlyList<WorkSection> Sections { get; private set; } = [];
    public IReadOnlyList<WorkLink> Shortcuts => OpenWorkQuery.Shortcuts(Role.Id);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Request.Query.ContainsKey("role") && WorkspaceRole.Find(Request.Query["role"]) is null)
            return BadRequest();
        Role = WorkspaceRole.Resolve(Request);
        try { Sections = await work.Load(Role.Id, Request.Query, ct); }
        catch (ArgumentException) { return BadRequest(); }
        return Page();
    }

    public Dictionary<string, string> PageValues(string section, int page)
    {
        var values = Sections.ToDictionary(s => s.Id + "Page", s => s.Page.ToString(System.Globalization.CultureInfo.InvariantCulture));
        values["role"] = Role.Id;
        values[section + "Page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return values;
    }

    public IActionResult OnPostSelectRole(string? workspaceRole)
    {
        var role = WorkspaceRole.Find(workspaceRole);
        if (role is null) return BadRequest();
        Response.Cookies.Append(WorkspaceRole.CookieName, role.Id, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax,
            Path = "/", MaxAge = TimeSpan.FromDays(365), IsEssential = true
        });
        return RedirectToPage("/OpenWork", new { role = role.Id });
    }
}
