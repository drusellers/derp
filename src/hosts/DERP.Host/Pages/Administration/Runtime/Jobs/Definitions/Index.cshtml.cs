using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Administration.Runtime.Jobs.Definitions;
public sealed class IndexModel(JobCatalog catalog) : AdminPageModel
{
    [BindProperty(SupportsGet=true)] public int Limit { get; set; } = 50;
    [BindProperty(SupportsGet=true)] public int Offset { get; set; }
    public JobPage<DERP.Abstractions.Scheduling.JobDefinition> Definitions { get; private set; } = null!;
    public Task<IActionResult> OnGet(CancellationToken ct) => Guard(async()=> { Definitions=await catalog.List(Limit,Offset,ct); return Page(); });
}
