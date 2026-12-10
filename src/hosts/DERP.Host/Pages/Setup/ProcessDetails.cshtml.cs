using DERP.Processes;
using DERP.Web.Pages.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

// Reference content never resolves business subjects or depends on guided presentation.
public sealed class ProcessDetailsModel(ProcessRegistry registry) : PageModel
{
    public ProcessLearningEntry Entry { get; private set; } = null!;

    public IActionResult OnGet([FromRoute] string processKey)
    {
        Entry = ProcessLearningEntry.From(registry).SingleOrDefault(e => e.Definition.Id == processKey)!;
        return Entry is null ? NotFound() : Page();
    }
}
