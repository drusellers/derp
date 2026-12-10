using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Configuration;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(ConfigurationDbContext db, IOperationAuthorizer authorizer) : PageModel
{
    public const int PageSize = 50;
    [BindProperty(SupportsGet = true), StringLength(512)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true), StringLength(100)] public string? EnvironmentName { get; set; }
    [BindProperty(SupportsGet = true)] public bool GlobalOnly { get; set; }
    [BindProperty(SupportsGet = true), AllowedValues(null, "active", "inactive", "deleted", "all")]
    public string? Status { get; set; } = "active";
    [BindProperty(SupportsGet = true)] public bool ShowValues { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public sealed record Row(string Key, string EnvironmentName, string? Value, string ContentType,
        string? Description, bool IsActive, bool IsDeleted, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt);
    public IReadOnlyList<Row> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadConfiguration", Guid.Empty, ct)) return StatusCode(403);
        Status ??= "active";
        Search = Search?.Trim();
        EnvironmentName = EnvironmentName?.Trim();
        if (GlobalOnly && !string.IsNullOrEmpty(EnvironmentName))
            ModelState.AddModelError(nameof(EnvironmentName), "Choose a named environment or global only, not both.");
        if (!ModelState.IsValid) return Page();

        var query = db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrEmpty(Search))
        {
            var key = ConfigurationKeys.NormalizeKey(Search);
            query = query.Where(e => e.NormalizedKey.Contains(key));
        }
        if (GlobalOnly) query = query.Where(e => e.EnvironmentName == "");
        else if (!string.IsNullOrEmpty(EnvironmentName)) query = query.Where(e => e.EnvironmentName == EnvironmentName);
        query = Status switch
        {
            "active" => query.Where(e => e.IsActive && !e.IsDeleted),
            "inactive" => query.Where(e => !e.IsActive && !e.IsDeleted),
            "deleted" => query.Where(e => e.IsDeleted),
            _ => query
        };
        var page = await query.OrderBy(e => e.NormalizedKey).ThenBy(e => e.EnvironmentName).ThenBy(e => e.Id)
            .Skip((PageNumber - 1) * PageSize).Take(PageSize + 1)
            .Select(e => new Row(e.Key, e.EnvironmentName, ShowValues ? e.Value : null, e.ContentType,
                e.Description, e.IsActive, e.IsDeleted, e.CreatedAt, e.ModifiedAt)).ToListAsync(ct);
        HasNext = page.Count > PageSize;
        Rows = page.Take(PageSize).Select(r => r with
            { Value = ShowValues && IsSensitiveKey(r.Key) ? "[Redacted]" : r.Value }).ToArray();
        return Page();
    }

    // A conservative diagnostic safeguard, not a guarantee that arbitrary configuration is secret-free.
    public static bool IsSensitiveKey(string key)
    {
        var normalized = string.Concat(key.Where(char.IsLetterOrDigit)).ToUpperInvariant();
        if (normalized.StartsWith("FREIGHTFEDEX") && normalized.EndsWith("ACCOUNTNUMBER")) return true;
        return new[] { "PASSWORD", "PASSWD", "SECRET", "TOKEN", "APIKEY", "PRIVATEKEY", "CONNECTIONSTRING", "CREDENTIAL", "ACCESSKEY" }
            .Any(normalized.Contains);
    }
}
