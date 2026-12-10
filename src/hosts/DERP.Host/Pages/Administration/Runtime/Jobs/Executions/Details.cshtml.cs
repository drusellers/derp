using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Administration.Runtime.Jobs.Executions;
public sealed class DetailsModel(JobOperations jobs) : AdminPageModel
{
    public ExecutionSnapshot Execution { get; private set; } = null!;
    public Task<IActionResult> OnGet(Guid id,CancellationToken ct) => Guard(async()=> { Execution=await jobs.GetExecution(id,ct); return Page(); });
}
