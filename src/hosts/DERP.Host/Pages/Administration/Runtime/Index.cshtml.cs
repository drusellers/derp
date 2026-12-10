using DERP.Abstractions;
using DERP.RuntimeManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Administration.Runtime;

[Screen("runtime.administration")]
public sealed class IndexModel(ScreenComposer composer, IOperationAuthorizer authorizer) : AdminPageModel, IRuntimeWorkspaceContext
{
    public Task<IActionResult> OnGet(CancellationToken ct) => Guard(async () =>
    {
        if (!await authorizer.IsAllowed("runtime.instances.read",Guid.Empty,ct)) return StatusCode(403);
        var tab = ScreenTabDefinition.Create<IRuntimeWorkspaceContext>("runtime.administration","content","Runtime Administration",
            "runtime.instances.read",_ => Guid.Empty,placements:[new("runtime.administration","main","runtime.instances",0)]);
        HttpContext.Features.Set(await composer.ComposeAsync("runtime.administration",this,ct,tab)); return Page();
    });
}
