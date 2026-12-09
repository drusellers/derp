using DERP.EventManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Events;

public sealed class ControlModel(EventOperations operations) : PageModel
{
    [TempData] public string? Notice { get; set; }
    public IActionResult OnGet() => NotFound();
    public async Task<IActionResult> OnPostAsync(string operation, Guid commandId, Guid targetId, Guid expectedRevision, string reason, bool confirm, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid || !confirm) return BadRequest("Confirm the operation and provide a reason.");
        var command = new EventControlCommand(commandId, targetId, expectedRevision, reason);
        try
        {
            _ = operation switch
            {
                "enable" => await operations.Enable(command, ct), "disable" => await operations.Disable(command, ct),
                "redrive" => await operations.Redrive(command, ct), _ => throw new ArgumentException("Unknown event control.")
            };
            Notice = operation == "redrive" ? "Retry budget granted. Attempt history and pause state are unchanged." : operation == "disable" ? "Subscription paused. New facts still queue deliveries." : "Subscription enabled. Eligible backlog can resume.";
            return RedirectToPage(operation == "redrive" ? "/Events/DeadLetters" : "/Events/Subscriptions");
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (DbUpdateConcurrencyException) { return new ObjectResult("State changed. Reload before retrying; the attempted change was not applied.") { StatusCode = 409 }; }
        catch (ArgumentException) { return BadRequest("A valid command UUID, revision and audit reason are required."); }
        catch (InvalidOperationException) { return new ObjectResult("Operation unavailable or command identity conflicts. Reload before retrying.") { StatusCode = 409 }; }
        catch (Npgsql.NpgsqlException) { return StatusCode(503, "Event storage is unavailable. Retry the same command identity after checking state."); }
    }
}
