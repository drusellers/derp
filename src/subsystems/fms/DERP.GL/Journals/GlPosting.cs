using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DERP.GL;

/// <summary>Trusted transaction-aware posting seam, not a dispatcher or a commit/retry owner.</summary>
public sealed class GlPosting(IOperationAuthorizer authorizer, ICurrentActor actor, TimeProvider clock,
    IEventPublisherFactory? eventPublishers)
{
    public async Task<JournalEntry> PostInTransaction(GlDbContext db, JournalEntry journal, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("GL posting requires the caller's transaction.");
        var ledger = await FinancialContextResolver.Ledger(db, journal.LedgerId == Guid.Empty ? null : journal.LedgerId, ct);
        await Require("PostToLedger", ledger.Id, ct);
        await Require("ReadLegalEntity", ledger.LegalEntityId, ct);
        if (journal.PostingIntent == JournalPostingIntent.Adjustment)
        {
            await Require("PostAdjustments", ledger.Id, ct);
            db.AuthorizedAdjustmentPostings.Add(journal.Id);
        }
        JournalSources.Require(journal.SourceModule);
        if (journal.Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            throw new InvalidOperationException("Only an editable journal can be posted.");
        var publisher = eventPublishers?.ForModule<DERP.ModuleDeclarations.GLModule>()
            ?? throw new InvalidOperationException("Configure the shared transactional event publisher before posting GL facts.");
        journal.LedgerId = ledger.Id;
        var now = clock.GetUtcNow(); var who = Actor();
        if (db.Entry(journal).State is EntityState.Detached or EntityState.Added && journal.CreatedAt == default)
        {
            journal.CreatedAt = now; journal.CreatedBy = who;
            foreach (var line in journal.Postings.Where(p => p.CreatedAt == default)) { line.CreatedAt = now; line.CreatedBy = who; }
        }
        journal.Post(now, who);
        if (db.Entry(journal).State == EntityState.Detached) db.Add(journal);
        await db.SaveChangesAsync(ct);
        await Publish(db, journal, ledger, JournalEvents.Posted, journal.Id, publisher, ct);
        return journal;
    }

    internal async Task PublishLifecycle(GlDbContext db, JournalEntry journal, string type, Guid factId, CancellationToken ct)
    {
        var ledger = await FinancialContextResolver.Ledger(db, journal.LedgerId, ct);
        var publisher = eventPublishers?.ForModule<DERP.ModuleDeclarations.GLModule>()
            ?? throw new InvalidOperationException("Configure the shared transactional event publisher before publishing GL facts.");
        await Publish(db, journal, ledger, type, factId, publisher, ct);
    }

    // Only trusted source-module corrections may use this seam; no manual/API source-override flag exists.
    internal async Task<JournalEntry> ReverseOwnedInTransaction(GlDbContext db, JournalEntry original, Guid reversalId,
        Guid commandId, DateOnly accountingDate, CancellationToken ct)
    {
        await Require("ReverseJournal", original.Id, ct);
        var reversal = original.Compensate(reversalId, accountingDate);
        await PostInTransaction(db, reversal, ct);
        await PublishLifecycle(db, reversal, JournalEvents.Reversed, commandId, ct);
        return reversal;
    }

    private static async Task Publish(GlDbContext db, JournalEntry journal, Ledger ledger, string type, Guid factId,
        ITransactionalEventPublisher publisher, CancellationToken ct)
    {
        var fact = new JournalFact(journal.Id, ledger.Id, ledger.LegalEntityId, journal.OccurrenceDate, journal.AccountingDate,
            ledger.FunctionalCurrency, journal.Postings.Sum(p => p.Debit), journal.Postings.Sum(p => p.Credit),
            journal.SourceModule, journal.SourceDocumentId, journal.SourceEffect, journal.ReversesJournalId);
        var references = new List<EventEntityReference> { new("fms.gl.journal", journal.Id),
            new("fms.gl.ledger", ledger.Id), new("fms.gl.legal-entity", ledger.LegalEntityId) };
        if (journal.ReversesJournalId is { } original) references.Add(new("fms.gl.journal", original));
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction() ?? throw new InvalidOperationException("GL publication requires the caller's transaction.");
        await publisher.Publish(transaction, type, new EventPublication<JournalFact>(factId, fact,
            journal.PostedAt ?? journal.ModifiedAt ?? journal.CreatedAt, CorrelationId: journal.ReversesJournalId ?? journal.Id,
            Subject: journal.Id.ToString(), Entities: references), ct);
    }

    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200
        ? actor.ActorId : throw new InvalidOperationException("A valid GL posting actor is required.");
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("GL posting access denied.");
    }
}
