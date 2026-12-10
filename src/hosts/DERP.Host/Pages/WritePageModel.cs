using DERP.Abstractions;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Pages;

/// <summary>Translate expected domain/save failures into form feedback, not database error pages.</summary>
public abstract class WritePageModel : PageModel
{
    public DecisionEvaluation? BlockedDecision { get; private set; }
    public string? BlockedOperation { get; private set; }
    public virtual OperationFailure? Failure => null;
    public string? PostingConfigurationKey { get; private set; }
    protected static void CheckVersion(Guid actual, Guid expected)
    {
        if (expected == Guid.Empty || actual != expected)
            throw new DbUpdateConcurrencyException("This record changed. Reload the page before saving.");
    }

    protected async Task<bool> TryWriteAsync(Func<Task> action)
    {
        try { await action(); return true; }
        catch (DERP.Web.Operations.PostingAccountSetupException ex)
        {
            PostingConfigurationKey = ex.ConfigurationKey;
            ModelState.AddModelError("", ex.Message);
        }
        catch (OperationBlockedException ex)
        {
            BlockedDecision = ex.Evaluation;
            BlockedOperation = ex.Operation;
            // Graph explanations are diagnostic questions, not validation messages.
            var failure = Failure;
            if (failure is { Reasons.Count: > 0 })
            {
                foreach (var reason in failure.Reasons)
                    ModelState.AddModelError("", reason.Message);
            }
            else
                ModelState.AddModelError("", "This action is blocked. Review the document status and decision details before retrying.");
        }
        catch (DbUpdateConcurrencyException)
        {
            Response.StatusCode = 409;
            ModelState.AddModelError("", "This record changed. Reload the page before saving.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" or "23503" or "23514" })
        {
            ModelState.AddModelError("", "The value is already in use, a referenced record is missing, or a database constraint rejected the change.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ModelState.AddModelError("", ex.Message);
        }
        return false;
    }
}
