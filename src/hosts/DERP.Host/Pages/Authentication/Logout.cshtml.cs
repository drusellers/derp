using System.Security.Claims;
using DERP.IAM;
using DERP.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace DERP.Web.Pages.Authentication;
public sealed class LogoutModel(IamAuthentication authentication) : PageModel
{
    public void OnGet() { }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (User.FindFirstValue(BrowserAuthentication.SessionClaim) is { } reference)
            await authentication.Revoke(reference, ct);
        await HttpContext.SignOutAsync(BrowserAuthentication.Scheme);
        return RedirectToPage("./Login");
    }
}
