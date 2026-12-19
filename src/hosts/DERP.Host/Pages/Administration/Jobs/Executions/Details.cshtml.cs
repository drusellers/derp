using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Pages.Administration.Runtime;

namespace DERP.Web.Pages.Administration.Jobs.Executions;
public sealed class DetailsModel(JobOperations jobs) : AdminPageModel
{
    public ExecutionSnapshot Execution { get; private set; } = null!;
    public Task<IActionResult> OnGet(Guid id,CancellationToken ct) => Guard(async()=> { Execution=await jobs.GetExecution(id,ct); return Page(); });
}
