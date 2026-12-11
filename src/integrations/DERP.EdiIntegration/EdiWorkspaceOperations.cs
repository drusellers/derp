using System.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

public sealed record EdiVolume(string TransactionSetCode, long Count);
public sealed record EdiWorkspaceMetrics(long DocumentsToday, long Processed, long Attention, long Failed, long Unprocessed,
    long UnresolvedItems, long UnresolvedLocations, IReadOnlyList<EdiVolume> Volume);
public sealed record EdiAttentionRow(Guid TransactionId, Guid DocumentId, Guid? PartnerId, string? BusinessReference,
    string TransactionSetCode, string Status, string Diagnostics);
public sealed record EdiRecentActivity(Guid TransactionId, int AttemptNumber, string Outcome, string Actor, DateTimeOffset StartedAt, string ProcessorKey);

/// <summary>Explicit company-wide aggregate permission; detail/history reads additionally enforce resource permissions.
/// Metrics count committed states and latest retained blockers, never inferred or seeded operational activity.</summary>
public sealed class EdiWorkspaceOperations(EdiDbContext db, PartnerOperations authorization, TimeProvider clock)
{
    private sealed class Counts
    {
        public long DocumentsToday { get; set; }
        public long Processed { get; set; }
        public long Attention { get; set; }
        public long Failed { get; set; }
        public long Unprocessed { get; set; }
        public long UnresolvedItems { get; set; }
        public long UnresolvedLocations { get; set; }
    }
    public async Task<EdiWorkspaceMetrics> Metrics(CancellationToken ct = default)
    {
        await authorization.Require("ReadEdiDashboard", Guid.Empty, ct);
        var start = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
        var end = start.AddDays(1);
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var counts = await db.Database.SqlQuery<Counts>($"""
            WITH latest AS (
                SELECT DISTINCT ON (transaction_id) transaction_id, diagnostics
                FROM edi.processing_attempts ORDER BY transaction_id, attempt_number DESC
            )
            SELECT
                (SELECT count(*) FROM edi.documents WHERE direction = 'Inbound' AND received_at >= {start} AND received_at < {end}) AS "DocumentsToday",
                (SELECT count(*) FROM edi.transactions WHERE processing_status = 'Processed') AS "Processed",
                (SELECT count(*) FROM edi.transactions WHERE processing_status IN ('NeedsAttention','Unsupported','Invalid','Failed')) AS "Attention",
                (SELECT count(*) FROM edi.transactions WHERE processing_status = 'Failed') AS "Failed",
                (SELECT count(*) FROM edi.transactions WHERE processing_status IN ('Received','Validated','ReadyForReview','Processing')) AS "Unprocessed",
                (SELECT count(*) FROM edi.transactions t JOIN latest a ON a.transaction_id = t.id WHERE t.processing_status = 'NeedsAttention'
                    AND jsonb_path_exists(a.diagnostics, '$.**.Code ? (@ == "unknown-item-reference" || @ == "inactive-item-reference" || @ == "conflicting-item-references")')) AS "UnresolvedItems",
                (SELECT count(*) FROM edi.transactions t JOIN latest a ON a.transaction_id = t.id WHERE t.processing_status = 'NeedsAttention'
                    AND jsonb_path_exists(a.diagnostics, '$.**.Code ? (@ == "unknown-ship-to-reference" || @ == "unknown-bill-to-reference" || @ == "conflicting-location-instructions")')) AS "UnresolvedLocations"
            """).SingleAsync(ct);
        var volume = await db.Transactions.AsNoTracking().GroupBy(x => x.TransactionSetCode).OrderBy(g => g.Key)
            .Select(g => new EdiVolume(g.Key, g.LongCount())).ToListAsync(ct);
        await snapshot.CommitAsync(ct);
        return new(counts.DocumentsToday, counts.Processed, counts.Attention, counts.Failed, counts.Unprocessed,
            counts.UnresolvedItems, counts.UnresolvedLocations, volume);
    }

    public async Task<IReadOnlyList<EdiAttentionRow>> Attention(CancellationToken ct = default)
    {
        await authorization.Require("ReadEdiAttentionQueue", Guid.Empty, ct);
        var rows = await db.Transactions.AsNoTracking().Where(x => x.ProcessingStatus == "NeedsAttention" || x.ProcessingStatus == "Failed"
            || x.ProcessingStatus == "Invalid" || x.ProcessingStatus == "Unsupported").OrderBy(x => x.Id).Take(100)
            .Select(x => new EdiAttentionRow(x.Id, x.DocumentId, x.PartnerId, x.BusinessReference, x.TransactionSetCode, x.ProcessingStatus,
                db.ProcessingAttempts.Where(a => a.TransactionId == x.Id).OrderByDescending(a => a.AttemptNumber).Select(a => a.Diagnostics).FirstOrDefault() ?? "[]"))
            .ToListAsync(ct);
        foreach (var row in rows) await Read(row.TransactionId, row.DocumentId, ct);
        return rows;
    }

    public async Task<IReadOnlyList<EdiRecentActivity>> Recent(CancellationToken ct = default)
    {
        await authorization.Require("ReadEdiRecentActivity", Guid.Empty, ct);
        var rows = await (from a in db.ProcessingAttempts.AsNoTracking() join t in db.Transactions.AsNoTracking() on a.TransactionId equals t.Id
            orderby a.StartedAt descending, a.Id
            select new { Activity = new EdiRecentActivity(t.Id, a.AttemptNumber, a.Outcome, a.Actor, a.StartedAt, a.ProcessorKey), t.DocumentId }).Take(20).ToListAsync(ct);
        foreach (var row in rows) await Read(row.Activity.TransactionId, row.DocumentId, ct);
        return rows.Select(x => x.Activity).ToArray();
    }
    private async Task Read(Guid transaction, Guid document, CancellationToken ct)
    { await authorization.Require("ReadEdiTransaction", transaction, ct); await authorization.Require("ReadEdiDocument", document, ct); }
}
