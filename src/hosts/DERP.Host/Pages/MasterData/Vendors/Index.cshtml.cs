using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.MasterRecords;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.MasterData.Vendors;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[Screen(VendorScreens.List)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(IOperationAuthorizer authorizer) : PageModel, IVendorListContext
{
    [BindProperty(SupportsGet = true), StringLength(200)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true), Range(1, MasterListResults.MaxPageNumber)] public int PageNumber { get; set; } = 1;
    public bool ValidSearch => ModelState.IsValid;
    public async Task<IActionResult> OnGetAsync(CancellationToken ct) =>
        await authorizer.IsAllowed("ReadVendor", Guid.Empty, ct) ? Page() : StatusCode(403);
}
