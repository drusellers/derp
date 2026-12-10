using DERP.RuntimeManagement;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Administration.Runtime.Instances;
public sealed class DetailsModel(RuntimeQueries queries) : AdminPageModel
{
    public RuntimeInstanceSummary Instance { get; private set; } = null!;
    public Task<IActionResult> OnGet(string id,CancellationToken ct) => Guard(async () => { Instance=await queries.Describe(id,ct); return Page(); });
}
