using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Planning;

public sealed record BulkRefreshOutcome(ProposalRefresh Request, string Outcome, ProposalResult? Result = null,
    OperationPreview? Preview = null, string? Message = null);
public sealed record BulkRefreshResult(IReadOnlyList<BulkRefreshOutcome> Rows);

/// <summary>Infrastructure interruption is an error, not a successful business outcome. Replay the same manifest.</summary>
public sealed class BulkRefreshInterruptedException(BulkRefreshResult partial, Exception inner)
    : Exception("Bulk refresh interrupted. Completed scopes remain committed; replay the original manifest to resolve unknown outcomes.", inner)
{
    public BulkRefreshResult Partial { get; } = partial;
}

/// <summary>Independent child commands; no batch transaction, implicit scope expansion or automatic buying.</summary>
public sealed class BulkProposalRefresh(PurchaseProposalOperations proposals)
{
    public static void Validate(IReadOnlyList<ProposalRefresh>? requests)
    {
        if (requests is null || requests.Count is < 1 or > 100 || requests.Any(r => r is null || r.CommandId == Guid.Empty
            || r.ItemId == Guid.Empty || r.WarehouseId == Guid.Empty || r.PlanningDate == default)
            || requests.Select(r => (r.ItemId,r.WarehouseId)).Distinct().Count() != requests.Count
            || requests.Select(r => r.CommandId).Distinct().Count() != requests.Count)
            throw new ArgumentException("Select 1–100 unique item/warehouse scopes with valid dates and distinct stable command UUIDs.");
    }
    public async Task<BulkRefreshResult> Run(IReadOnlyList<ProposalRefresh> requests, bool preview, CancellationToken ct = default)
    {
        Validate(requests);
        var rows = new List<BulkRefreshOutcome>();
        foreach (var request in requests)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                if (preview)
                {
                    var result = await proposals.ExplainRefresh(request, ct);
                    rows.Add(new(request,result.Evaluation.Outcome,Preview: result));
                }
                else rows.Add(new(request,BulkRefreshOutcomes.Refreshed,await proposals.Refresh(request, ct)));
            }
            catch (UnauthorizedAccessException) { rows.Add(new(request,BulkRefreshOutcomes.Denied,Message: "Access denied.")); }
            catch (OperationBlockedException) { rows.Add(new(request,BulkRefreshOutcomes.Blocked,Message: "Planning inputs changed, are incomplete, or the receiving warehouse is inactive.")); }
            catch (KeyNotFoundException) { rows.Add(new(request,BulkRefreshOutcomes.NotFound,Message: "Scope was not found.")); }
            catch (DbUpdateConcurrencyException) { rows.Add(new(request,BulkRefreshOutcomes.Conflict,Message: "Scope changed; reload before a new refresh.")); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" or "23503" or "23514" or "40001" or "40P01" })
            { rows.Add(new(request,BulkRefreshOutcomes.Conflict,Message: "A concurrent change or database constraint rejected this scope.")); }
            catch (PostgresException ex) when (ex.SqlState is "40001" or "40P01")
            { rows.Add(new(request,BulkRefreshOutcomes.Conflict,Message: "Concurrent changes exhausted retries; replay this scope.")); }
            catch (InvalidOperationException ex) when (ex.Message == "Command UUID belongs to another request or actor.")
            { rows.Add(new(request,BulkRefreshOutcomes.Conflict,Message: "Command UUID belongs to another request or actor.")); }
            catch (Exception ex)
            {
                rows.Add(new(request,BulkRefreshOutcomes.Unknown,Message: "Interrupted; replay this command UUID to resolve its outcome."));
                rows.AddRange(requests.Skip(rows.Count).Select(r => new BulkRefreshOutcome(r,BulkRefreshOutcomes.Unattempted)));
                throw new BulkRefreshInterruptedException(new(rows),ex);
            }
        }
        return new(rows);
    }
}
