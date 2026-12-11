using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Edi;
using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Edi;

[Screen(EdiScreens.Workspace)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Master)]
public sealed class IndexModel(ScreenComposer composer, PartnerOperations authorization) : PageModel, IEdiWorkspaceContext
{
    public async Task OnGetAsync(CancellationToken ct)
    {
        await authorization.Require("ReadEdiDashboard", Guid.Empty, ct);
        var layout = ScreenTabDefinition.Create<IEdiWorkspaceContext>(EdiScreens.Workspace, "overview", "EDI Management",
            "ReadEdiDashboard", _ => Guid.Empty, placements: EdiUiRegistration.Placements.ToArray());
        HttpContext.Features.Set(await composer.ComposeAsync(EdiScreens.Workspace, this, ct, layout));
    }
}
