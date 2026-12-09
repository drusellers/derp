using System.ComponentModel.DataAnnotations;
using DERP.Processes;
using DERP.Web.Processes;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Processes;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[Screen(ProcessScreens.Walkthrough)]
public sealed class DetailsModel(ProcessRegistry registry, ProcessWizard wizard, ProcessPresentation presentation) : PageModel
{
    [BindProperty(SupportsGet = true), StringLength(50)] public string? OrderNumber { get; set; }
    public ProcessDefinition Definition { get; private set; } = null!;
    public WizardAttachment? Attachment { get; private set; }
    public ProcessStep Current { get; private set; } = null!;
    public ProcessStep? Previous { get; private set; }
    public ProcessStep? Next { get; private set; }
    public Guid? SubjectId { get; private set; }
    public bool SupportsAttachment => wizard.Supports(Definition.Id);
    public string SubjectLabel => wizard.SubjectLabel(Definition.Id);
    public ProcessLearningEntry Entry => ProcessLearningEntry.From(registry).Single(e => e.Definition.Id == Definition.Id);
    public WizardDestination? Operation => Attachment is null || Evaluation(Current)?.Readiness == StepReadiness.Unavailable ? null : Attachment.Destinations.GetValueOrDefault(Current.Key);
    public StepEvaluation? Evaluation(ProcessStep step) => step.UnavailableReason is { } reason
        ? new(step.Key, StepReadiness.Unavailable, StepCompletion.NotStarted, [reason])
        : Attachment?.Evaluation.Steps.Single(s => s.StepKey == step.Key);
    public static string Measure(string key) => key switch
    {
        "schedule" => "Fully scheduled lines", "goods" => "Fully processed physical lines", "invoice" => "Fully posted billing lines",
        "allocation" => "Outstanding lines fully covered by current allocations", "cash" => "Posted related cash amount", "prepayment" => "Posted order funding amount", _ => "Observed progress"
    };
    public async Task<IActionResult> OnGetAsync(string processKey, Guid? subjectId, string? step, CancellationToken ct)
    {
        if (!presentation.Visible) return NotFound(); // Before subject lookup, authorization or projection loading.
        if (Request.Query.ContainsKey("processKey") ||
            RouteData.Values.ContainsKey("step") && Request.Query.ContainsKey("step"))
            return BadRequest();
        Definition = registry.Find(processKey)!;
        if (Definition?.Steps is not { Count: > 0 }) return NotFound();
        if (step is not null && !Definition.Steps.Any(s => s.Key == step)) return NotFound();
        if (!ModelState.IsValid || Request.Query["subjectId"].Count > 1 || Request.Query["OrderNumber"].Count > 1 || Request.Query["step"].Count > 1)
            return BadRequest();
        if (subjectId == Guid.Empty || subjectId is not null && OrderNumber is not null) return BadRequest();
        if (!SupportsAttachment && (subjectId is not null || OrderNumber is not null)) return BadRequest();
        if (OrderNumber is not null)
        {
            if (string.IsNullOrWhiteSpace(OrderNumber)) return BadRequest();
            var found = await wizard.Find(processKey, OrderNumber, ct);
            if (found is null) return NotFound();
            // Resolve/authorize before rendering or exposing the subject UUID in bookmark links.
            subjectId = found;
        }
        try
        {
            if (subjectId is { } id) Attachment = await wizard.Resolve(processKey, id, ct);
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
        SubjectId = subjectId;
        var chosen = step ?? (Attachment is null ? Definition.Steps[0].Key : Attachment.RecommendedStep ?? Definition.Steps[0].Key);
        Current = Definition.Steps.Single(s => s.Key == chosen);
        // Validate and authorize legacy bookmarks before emitting a canonical destination.
        if (!RouteData.Values.ContainsKey("step") && Request.Query.ContainsKey("step"))
            return RedirectToPage("./Details", new { processKey, step = chosen, subjectId });
        var index = Definition.Steps.ToList().FindIndex(s => s.Key == chosen);
        Previous = index > 0 ? Definition.Steps[index - 1] : null;
        Next = index + 1 < Definition.Steps.Count ? Definition.Steps[index + 1] : null;
        return Page();
    }
}
