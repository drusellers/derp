using DERP.Processes;
using DERP.Web.Pages.Processes;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

// Read-only documentation remains available independently of guided presentation and business records.
public sealed class ProcessesModel(ProcessRegistry registry) : PageModel
{
    public IReadOnlyList<ProcessLearningEntry> Processes { get; private set; } = [];
    public void OnGet() => Processes = ProcessLearningEntry.From(registry);
}
