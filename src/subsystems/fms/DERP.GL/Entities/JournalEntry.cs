using DERP.Data;

namespace DERP.GL;

public enum JournalEntryStatus { Draft, Posted }

/// <summary>A balanced accounting document containing debit and credit postings.</summary>
public sealed class JournalEntry : Entity<Guid>
{
    private readonly List<Posting> postings = [];
    private JournalEntry() { }

    public JournalEntry(DateOnly accountingDate, string description, string? sourceModule = null, string? sourceDocumentId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (accountingDate == default || description.Length > 500)
            throw new ArgumentException("An accounting date and description (up to 500 characters) are required.");
        if ((sourceModule is null) != (sourceDocumentId is null)
            || sourceModule is not null && (string.IsNullOrWhiteSpace(sourceModule) || sourceModule.Length > 50)
            || sourceDocumentId is not null && (string.IsNullOrWhiteSpace(sourceDocumentId) || sourceDocumentId.Length > 200))
            throw new ArgumentException("Supply both source module and document ID, or neither.");
        Id = Guid.NewGuid();
        AccountingDate = accountingDate;
        Description = description;
        SourceModule = sourceModule;
        SourceDocumentId = sourceDocumentId;
    }

    public DateOnly AccountingDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string? SourceModule { get; private set; }
    public string? SourceDocumentId { get; private set; }
    public JournalEntryStatus Status { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public IReadOnlyCollection<Posting> Postings => postings.AsReadOnly();

    public void AddPosting(Guid accountId, decimal debit, decimal credit)
    {
        if (Status != JournalEntryStatus.Draft)
            throw new InvalidOperationException("Posted journal entries cannot be changed.");
        postings.Add(new Posting(Id, postings.Count + 1, accountId, debit, credit));
    }

    public void Post(DateTimeOffset postedAt, string postedBy)
    {
        if (Status != JournalEntryStatus.Draft)
            throw new InvalidOperationException("The journal entry is already posted.");
        ArgumentException.ThrowIfNullOrWhiteSpace(postedBy);
        if (postedAt == default || postedBy.Length > 200)
            throw new ArgumentException("A posting timestamp and actor (up to 200 characters) are required.");
        ValidateBalance();
        Status = JournalEntryStatus.Posted;
        PostedAt = postedAt.ToUniversalTime();
        PostedBy = postedBy;
    }

    internal void ValidateBalance()
    {
        if (postings.Count < 2 || postings.Sum(p => p.Debit) != postings.Sum(p => p.Credit))
            throw new InvalidOperationException("Posting requires at least two lines and equal debits and credits.");
    }
}
