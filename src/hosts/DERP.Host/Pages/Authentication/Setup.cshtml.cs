using DERP.IAM;
using DERP.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace DERP.Web.Pages.Authentication;

[RequestSizeLimit(8192)]
public sealed class SetupModel(IamAuthentication authentication, IEngineAuthenticationState state) : PageModel
{
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string Confirmation { get; set; } = "";
    public async Task<IActionResult> OnGetAsync(CancellationToken ct) =>
        await state.State(ct) == EngineAuthenticationState.Ready ? RedirectToPage("./Login") : Page();
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!AuthRequestGate.LocalSetup(HttpContext)) return StatusCode(403);
        try
        {
            await authentication.Bootstrap(Password, Confirmation, ct);
            return RedirectToPage("./Login");
        }
        catch (ArgumentException) { ModelState.AddModelError("", "Supply matching passwords of 15–128 characters."); }
        catch (InvalidOperationException) { ModelState.AddModelError("", "Setup is already complete or existing IAM history requires operator review."); }
        finally { Password = Confirmation = ""; }
        return Page();
    }
}
