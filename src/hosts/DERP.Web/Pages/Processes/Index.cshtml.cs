using DERP.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Processes;

public sealed class IndexModel(ProcessPresentation presentation, ProcessRegistry registry) : PageModel
{
    public IReadOnlyList<ProcessLearningEntry> Processes { get; private set; } = [];
    public IActionResult OnGet()
    {
        if (!presentation.Visible) return NotFound();
        Processes = ProcessLearningEntry.From(registry);
        return Page();
    }
}
