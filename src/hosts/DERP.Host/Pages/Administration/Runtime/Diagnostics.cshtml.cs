using DERP.Abstractions.Runtime;
using DERP.RuntimeManagement;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Administration.Runtime;
public sealed class DiagnosticsModel(RuntimeQueries queries, IRuntimeContext runtime) : AdminPageModel
{
    public IRuntimeContext Current => runtime;
    public Task<IActionResult> OnGet(CancellationToken ct) => Guard(async () => { await queries.Roles(ct); return Page(); });
}
