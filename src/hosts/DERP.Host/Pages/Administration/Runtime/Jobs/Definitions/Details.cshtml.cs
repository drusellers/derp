using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Administration.Runtime.Jobs.Definitions;
public sealed class DetailsModel(JobCatalog catalog) : AdminPageModel
{
    public JobDefinitionDetail Job { get; private set; } = null!;
    public Task<IActionResult> OnGet(string key,CancellationToken ct) => Guard(async()=> { Job=await catalog.Describe(key,ct); return Page(); });
}
