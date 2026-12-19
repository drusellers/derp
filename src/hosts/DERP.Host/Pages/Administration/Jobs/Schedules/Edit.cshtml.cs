using System.Text.Json;
using DERP.Abstractions.Scheduling;
using DERP.Scheduling;
using Microsoft.AspNetCore.Mvc;
using DERP.Web.Pages.Administration.Runtime;

namespace DERP.Web.Pages.Administration.Jobs.Schedules;
public sealed class EditModel(JobOperations jobs, JobCatalog catalog, DERP.Abstractions.IOperationAuthorizer authorizer) : AdminPageModel
{
    [BindProperty] public Guid ScheduleId { get; set; }
    [BindProperty] public Guid? Revision { get; set; }
    [BindProperty] public string JobKey { get; set; } = "scheduling.diagnostic";
    [BindProperty] public string Name { get; set; } = "Runtime diagnostic";
    [BindProperty] public string Cron { get; set; } = "0 0/15 * * * ?";
    [BindProperty] public string Zone { get; set; } = "UTC";
    [BindProperty] public bool Enabled { get; set; }
    [BindProperty] public Guid? CompanyId { get; set; }
    [BindProperty] public string Parameters { get; set; } = "{}";
    [BindProperty] public JobMisfirePolicy Misfire { get; set; }
    public string? ExistingScheduleName { get; private set; }
    public Task<IActionResult> OnGet([FromRoute] Guid? id,string? jobKey,CancellationToken ct) => Guard(async () =>
    {
        ScheduleId=id??Guid.NewGuid();
        if (!await authorizer.IsAllowed("scheduling.schedules.manage",ScheduleId,ct)) return StatusCode(403);
        if (id is { } existing)
        {
            var row=await jobs.GetSchedule(existing,ct); Revision=row.Revision; JobKey=row.JobKey; Name=row.Name; ExistingScheduleName=row.Name;
            Cron=row.CronExpression; Zone=row.TimeZoneId; Enabled=row.IsEnabled; CompanyId=row.CompanyId;
            Parameters=row.Parameters.GetRawText(); Misfire=row.MisfirePolicy;
        }
        else
        {
            var definition=(await catalog.Describe(jobKey??JobKey,ct)).Definition;
            JobKey=definition.Key; Name=definition.Name; Cron=definition.DefaultCron??"0 0 6 * * ?";
        }
        return Page();
    });
    public Task<IActionResult> OnPost(CancellationToken ct) => Guard(async () =>
    {
        var routeId=RouteData.Values["id"]?.ToString();
        if (routeId is not null && (!Guid.TryParse(routeId,out var id) || id!=ScheduleId || Revision is null)) return BadRequest();
        if (routeId is null && Revision is not null) return BadRequest();
        using var parameters=JsonDocument.Parse(Parameters);
        var row=await jobs.Save(new(ScheduleId,JobKey,Name,Cron,Zone,Enabled,CompanyId,parameters.RootElement,Misfire,Revision),ct);
        return RedirectToPage("Details",new { id=row.Id });
    });
}
