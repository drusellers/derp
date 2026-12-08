using DERP.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.ScreenManagement;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class TemplatesModel(IOperationAuthorizer authorizer) : PageModel
{
    public async Task<IActionResult> OnGetAsync(CancellationToken ct) =>
        await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct) ? Page() : StatusCode(403);

    public IActionResult OnPost() => StatusCode(405);
}
