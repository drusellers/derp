using DERP.Abstractions;
using DERP.Scheduling;
using DERP.Web.Pages.Administration.Runtime;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Administration.Jobs;

public sealed class IndexModel(IOperationAuthorizer authorizer, JobOperations jobs) : AdminPageModel
{
    public JobPage<ExecutionSnapshot>? RecentExecutions { get; private set; }

    public Task<IActionResult> OnGetAsync(CancellationToken ct) => Guard(async () =>
    {
        var sections = await JobNavigation.VisibleSections(authorizer, ct);
        if (sections.Count == 0) return StatusCode(403);
        if (sections.Any(tab => tab.Permission == JobNavigation.ExecutionsRead))
            RecentExecutions = await jobs.ListExecutions(limit: 10, ct: ct);
        return Page();
    });
}
