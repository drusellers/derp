using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed record JournalDraftLine(string Account, decimal Debit, decimal Credit);
public sealed record CreateJournalDraft(Guid Id, DateOnly Date, string Description, string? SourceModule = null,
    string? SourceDocumentId = null, IReadOnlyList<JournalDraftLine>? Lines = null);
public sealed record AppendJournalLine(Guid Id, Guid? ExpectedVersion, string Account, decimal Debit, decimal Credit);
public sealed record PostJournal(Guid Id, Guid? ExpectedVersion = null);
/// <summary>Shared manual journal commands. Saves retain normal GL balance/period/posted-history guards.</summary>
public sealed class JournalMaintenance(GlDbContext db, IOperationAuthorizer authorizer, ICurrentActor actor,
    TimeProvider clock)
{
    public async Task<JournalEntry> Create(CreateJournalDraft request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A journal ID is required. Reload the form.");
        await Require("MaintainJournal", request.Id, ct);
        if (request.SourceModule is not null || request.SourceDocumentId is not null)
            throw new ArgumentException("Source journals are managed by their business process.");
        var existing = await db.JournalEntries.Include(j => j.Postings).SingleOrDefaultAsync(j => j.Id == request.Id, ct);
        if (existing is not null)
        {
            if (existing.Description != request.Description || existing.AccountingDate != request.Date
                || existing.SourceModule != request.SourceModule || existing.SourceDocumentId != request.SourceDocumentId
                || request.Lines is { Count: > 0 }) throw new ArgumentException("This journal ID belongs to another request.");
            return existing;
        }
        var journal = new JournalEntry(request.Date, request.Description, request.SourceModule, request.SourceDocumentId) { Id = request.Id };
        foreach (var line in request.Lines ?? [])
        {
            if (line is null || string.IsNullOrWhiteSpace(line.Account)) throw new ArgumentException("Every line requires an account number.");
            var account = await Account(line.Account, ct);
            journal.AddPosting(account.Id, line.Debit, line.Credit);
        }
        db.JournalEntries.Add(journal); await db.SaveChangesAsync(ct); return journal;
    }
    public async Task<JournalEntry> Append(AppendJournalLine request, CancellationToken ct = default)
    {
        var journal = await Load(request.Id, request.ExpectedVersion, ct);
        var account = await Account(request.Account, ct);
        journal.AddPosting(account.Id, request.Debit, request.Credit);
        await db.SaveChangesAsync(ct); return journal;
    }
    public async Task<JournalEntry> Post(PostJournal request, CancellationToken ct = default)
    {
        var journal = await Load(request.Id, request.ExpectedVersion, ct);
        if (string.IsNullOrWhiteSpace(actor.ActorId)) throw new InvalidOperationException("A posting actor is required.");
        journal.Post(clock.GetUtcNow(), actor.ActorId);
        await db.SaveChangesAsync(ct); return journal;
    }
    private async Task<JournalEntry> Load(Guid id, Guid? expectedVersion, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new ArgumentException("A journal ID is required.");
        await Require("MaintainJournal", id, ct);
        var journal = await db.JournalEntries.Include(j => j.Postings).SingleOrDefaultAsync(j => j.Id == id, ct)
            ?? throw new KeyNotFoundException($"Journal '{id}' was not found.");
        if (expectedVersion is { } version && (version == Guid.Empty || journal.Version != version))
            throw new DbUpdateConcurrencyException("The journal changed. Reload it.");
        if (journal.SourceModule is not null || journal.SourceDocumentId is not null)
            throw new ArgumentException("Source journals are managed by their business process.");
        return journal;
    }
    private async Task<Account> Account(string number, CancellationToken ct)
    {
        await Require("ReadAccount", Guid.Empty, ct);
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Number == number, ct)
            ?? throw new KeyNotFoundException($"Account '{number}' was not found.");
        await Require("ReadAccount", account.Id, ct);
        if (!account.IsActive) throw new ArgumentException("Select an active account.");
        return account;
    }
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Journal access denied.");
    }
}
