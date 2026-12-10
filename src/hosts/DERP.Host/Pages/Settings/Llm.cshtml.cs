using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LlmModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Llm/Providers");
    public IActionResult OnPost() => BadRequest("LLM management has moved. Reload /llm/providers before saving.");
    public IActionResult OnPostTest() => BadRequest("Reload /llm/providers and select an approved model before testing.");
}
