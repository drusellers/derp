using DERP.Abstractions;
using DERP.Scheduling;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Pages.Administration.Runtime;

namespace DERP.Web.Pages.Administration.Jobs;
public abstract class SchedulingListPage(ScreenComposer composer,IOperationAuthorizer authorizer,string screen,string permission) : AdminPageModel,ISchedulingWorkspaceContext
{
    [BindProperty(SupportsGet=true)] public int Limit { get; set; } = 50;
    [BindProperty(SupportsGet=true)] public int Offset { get; set; }
    [BindProperty(SupportsGet=true)] public Guid? ScheduleId { get; set; }
    [BindProperty(SupportsGet=true)] public string? JobKey { get; set; }
    public Task<IActionResult> OnGet(CancellationToken ct) => Guard(async() =>
    {
        if (!await authorizer.IsAllowed(permission,Guid.Empty,ct)) return StatusCode(403);
        var layout=ScreenTabDefinition.Create<ISchedulingWorkspaceContext>(screen,"content","Scheduled work",permission,_=>Guid.Empty,
            placements:[new(screen,"main",screen,0)]);
        HttpContext.Features.Set(await composer.ComposeAsync(screen,this,ct,layout)); return Page();
    });
}
