using DERP.Abstractions;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class OpenWorkModel(OpenWorkQuery work) : PageModel
{
    public ErpRole Role { get; private set; } = ErpRoles.Get("sales");

    public bool Overview => !Request.Query.ContainsKey("role");
    public IReadOnlyList<DepartmentWork> Departments { get; private set; } = [];
    public IReadOnlyList<WorkSection> Sections { get; private set; } = [];
    public IReadOnlyList<WorkLink> Shortcuts => OpenWorkQuery.Shortcuts(Role.Id);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Request.Query.ContainsKey("role") && WorkspaceRole.Find(Request.Query["role"]) is null)
            return BadRequest();
        Role = WorkspaceRole.Resolve(Request);
        try
        {
            if (Overview)
            {
                var departments = new List<DepartmentWork>();
                // Scoped owner services share contexts; do not run these reads concurrently.
                foreach (var role in ErpRoles.BusinessOwners)
                    departments.Add(new(role, await work.Load(role.Id, new QueryCollection(), ct)));
                Departments = departments;
            }
            else
                Sections = await work.Load(Role.Id, Request.Query, ct);
        }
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

    public IActionResult OnPostSelectRole(string? workspaceRole, string? returnUrl = null)
    {
        var role = WorkspaceRole.Find(workspaceRole);
        if (role is null) return BadRequest();
        Response.Cookies.Append(WorkspaceRole.CookieName, role.Id, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax,
            Path = "/", MaxAge = TimeSpan.FromDays(365), IsEssential = true
        });
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            var target = Url.Content(returnUrl);
            var fragmentAt = target.IndexOf('#');
            var fragment = fragmentAt >= 0 ? target[fragmentAt..] : "";
            var pathAndQuery = fragmentAt >= 0 ? target[..fragmentAt] : target;
            var queryAt = pathAndQuery.IndexOf('?');
            var path = queryAt >= 0 ? pathAndQuery[..queryAt] : pathAndQuery;
            // Open Work's explicit query overrides its cookie; update it to match the new selection.
            if (string.Equals(path.TrimEnd('/'), Url.Content("~/open-work").TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                var query = QueryHelpers.ParseQuery(queryAt >= 0 ? pathAndQuery[queryAt..] : "");
                query["role"] = role.Id;
                target = QueryHelpers.AddQueryString(path, query) + fragment;
            }
            return LocalRedirect(target);
        }
        return RedirectToPage("/OpenWork", new { role = role.Id });
    }
}
