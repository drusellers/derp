using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Administration.Runtime;

public abstract class AdminPageModel : PageModel
{
    protected async Task<IActionResult> Guard(Func<Task<IActionResult>> action)
    {
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) return BadRequest("Invalid administration input.");
        try { return await action(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (Exception error) when (error is ArgumentException or FormatException or System.Text.Json.JsonException)
        { return BadRequest("Invalid input. Check the job parameter schema, identities, cron and time zone."); }
        catch (DbUpdateConcurrencyException) { return StatusCode(409,"Schedule changed. Reload before retrying."); }
        catch (InvalidOperationException) { return StatusCode(409,"Operation conflicts with current state or job availability."); }
        catch (Npgsql.NpgsqlException) { return StatusCode(503,"Storage is unavailable. Check connectivity and explicit migrations."); }
    }
}
