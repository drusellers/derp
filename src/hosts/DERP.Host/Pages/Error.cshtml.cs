using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public sealed class ErrorModel : PageModel
{
    public int ErrorStatus { get; private set; }
    public void OnGet(int? statusCode)
    {
        ErrorStatus = statusCode is >= 400 and <= 599 ? statusCode.Value : 500;
        Response.StatusCode = ErrorStatus;
    }
}
