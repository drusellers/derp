using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Pages.Administration.Runtime;

namespace DERP.Web.Pages.Administration.Jobs.Definitions;
public sealed class IndexModel(JobCatalog catalog) : AdminPageModel
{
    [BindProperty(SupportsGet=true)] public int Limit { get; set; } = 50;
    [BindProperty(SupportsGet=true)] public int Offset { get; set; }
    public JobListPage<DERP.Abstractions.Scheduling.JobDefinition> Definitions { get; private set; } = null!;

    public Task<IActionResult> OnGet(CancellationToken ct) => Guard(async () =>
    {
        Definitions = await JobListPage<DERP.Abstractions.Scheduling.JobDefinition>.Load(
            (offset, token) => catalog.List(Limit, offset, token), Offset, ct);
        return Page();
    });
}
