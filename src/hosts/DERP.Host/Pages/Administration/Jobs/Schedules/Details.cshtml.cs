using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Pages.Administration.Runtime;

namespace DERP.Web.Pages.Administration.Jobs.Schedules;
public sealed class DetailsModel(JobOperations jobs, DERP.Abstractions.IOperationAuthorizer authorizer) : AdminPageModel
{
    public ScheduleSnapshot Schedule { get; private set; } = null!;
    public Guid RequestId { get; private set; }
    public bool CanManage { get; private set; }
    public bool CanRun { get; private set; }
    public Task<IActionResult> OnGet(Guid id,CancellationToken ct) => Guard(async()=>
    {
        Schedule=await jobs.GetSchedule(id,ct); RequestId=Guid.NewGuid();
        CanManage=await authorizer.IsAllowed("scheduling.schedules.manage",id,ct);
        CanRun=await authorizer.IsAllowed("scheduling.schedules.run",id,ct); return Page();
    });
    public Task<IActionResult> OnPostPause(Guid expectedRevision,bool confirmed,CancellationToken ct) => Control(expectedRevision,confirmed,false,ct);
    public Task<IActionResult> OnPostResume(Guid expectedRevision,bool confirmed,CancellationToken ct) => Control(expectedRevision,confirmed,true,ct);
    private Task<IActionResult> Control(Guid revision,bool confirmed,bool enable,CancellationToken ct) => Guard(async() =>
    {
        if (!confirmed) return BadRequest("Confirm the schedule change.");
        var request=new ControlJobSchedule(Guid.Parse(RouteData.Values["id"]!.ToString()!),revision);
        if (enable) await jobs.Resume(request,ct); else await jobs.Pause(request,ct);
        return RedirectToPage(new {id=request.Id});
    });
    public Task<IActionResult> OnPostRun(Guid requestId,bool confirmed,CancellationToken ct) => Guard(async() =>
    {
        if (!confirmed) return BadRequest("Confirm manual submission.");
        var receipt=await jobs.Run(new(Guid.Parse(RouteData.Values["id"]!.ToString()!),requestId),ct);
        return RedirectToPage("../Executions/Details",new { id=receipt.ExecutionId });
    });
}
