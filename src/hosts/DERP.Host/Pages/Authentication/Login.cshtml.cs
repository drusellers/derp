using DERP.IAM;
using DERP.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;
namespace DERP.Web.Pages.Authentication;

[RequestSizeLimit(8192)]
public sealed class LoginModel(IamAuthentication authentication, TimeProvider clock) : PageModel
{
    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public IActionResult OnGet() => Page();
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var session = await authentication.Login(UserName, Password, ct);
        Password = "";
        if (session is null)
        {
            ModelState.AddModelError("", "Invalid username or password.");
            return Page();
        }
        // The protected ticket carries only the opaque reference, not a password or permission grant.
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(BrowserAuthentication.SessionClaim, session.Reference)], BrowserAuthentication.Scheme));
        await HttpContext.SignInAsync(BrowserAuthentication.Scheme, principal,
            new AuthenticationProperties { IsPersistent = false, AllowRefresh = false,
                IssuedUtc = clock.GetUtcNow(), ExpiresUtc = clock.GetUtcNow().AddHours(8) });
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
