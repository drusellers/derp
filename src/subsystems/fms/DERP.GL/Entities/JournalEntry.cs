using DERP.Data;

namespace DERP.GL;

public enum JournalPostingIntent { Standard, Adjustment }

public enum JournalEntryStatus { Draft = 0, Posted = 1, Validated = 2, Cancelled = 3 }

/// <summary>A balanced accounting document containing debit and credit postings.</summary>
public sealed class JournalEntry : Entity<Guid>
{
    private readonly List<Posting> postings = [];
    private JournalEntry() { }

    public JournalEntry(DateOnly accountingDate, string description, string? sourceModule = null, string? sourceDocumentId = null, Guid ledgerId = default,
        string sourceEffect = "original", DateOnly? occurrenceDate = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (accountingDate == default || description.Length > 500)
            throw new ArgumentException("An accounting date and description (up to 500 characters) are required.");
        if ((sourceModule is null) != (sourceDocumentId is null)
            || sourceModule is not null && (string.IsNullOrWhiteSpace(sourceModule) || sourceModule.Length > 50)
            || sourceDocumentId is not null && (string.IsNullOrWhiteSpace(sourceDocumentId) || sourceDocumentId.Length > 200))
            throw new ArgumentException("Supply both source module and document ID, or neither.");
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceEffect);
        if (sourceEffect.Length > 100 || sourceEffect.Any(char.IsControl) || occurrenceDate == default(DateOnly))
            throw new ArgumentException("A valid source effect and business occurrence date are required.");
        Id = Guid.NewGuid();
        LedgerId = ledgerId;
        AccountingDate = accountingDate;
        OccurrenceDate = occurrenceDate ?? accountingDate;
        SourceEffect = sourceEffect.Trim();
        Description = description;
        SourceModule = sourceModule;
        SourceDocumentId = sourceDocumentId;
    }

    public Guid LedgerId { get; internal set; }
    public Guid ChartOfAccountsId { get; internal set; }
    public DateOnly AccountingDate { get; private set; }
    public DateOnly OccurrenceDate { get; private set; }
    public DateTimeOffset RecordedAt => CreatedAt;
    public JournalPostingIntent PostingIntent { get; private set; }
    internal void MarkAdjustment() => PostingIntent = JournalPostingIntent.Adjustment;
    public string SourceEffect { get; private set; } = "original";
    public Guid? ReversesJournalId { get; private set; }
    public DateTimeOffset? ValidatedAt { get; private set; }
    public string? ValidatedBy { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string? SourceModule { get; private set; }
    public string? SourceDocumentId { get; private set; }
    public JournalEntryStatus Status { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public IReadOnlyCollection<Posting> Postings => postings.AsReadOnly();

    public void AddPosting(Guid accountId, decimal debit, decimal credit, Guid? dimensionSetId = null)
    {
        if (Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            throw new InvalidOperationException("Posted or cancelled journal entries cannot be changed.");
        var posting = new Posting(Id, postings.Count + 1, accountId, debit, credit, dimensionSetId);
        Status = JournalEntryStatus.Draft; ValidatedAt = null; ValidatedBy = null;
        postings.Add(posting);
    }

    public void Post(DateTimeOffset postedAt, string postedBy)
    {
        if (Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            throw new InvalidOperationException("The journal entry is already posted or cancelled.");
        ArgumentException.ThrowIfNullOrWhiteSpace(postedBy);
        if (postedAt == default || postedBy.Length > 200)
            throw new ArgumentException("A posting timestamp and actor (up to 200 characters) are required.");
        MarkValidated(postedAt, postedBy);
        Status = JournalEntryStatus.Posted;
        PostedAt = postedAt.ToUniversalTime();
        PostedBy = postedBy;
    }

    internal void MarkValidated(DateTimeOffset at, string who)
    {
        if (Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            throw new InvalidOperationException("Only an editable journal can be validated.");
        if (at == default || string.IsNullOrWhiteSpace(who) || who.Length > 200)
            throw new ArgumentException("A validation timestamp and actor are required.");
        ValidateBalance(); Status = JournalEntryStatus.Validated; ValidatedAt = at.ToUniversalTime(); ValidatedBy = who;
    }

    internal void Cancel()
    {
        if (Status is not (JournalEntryStatus.Draft or JournalEntryStatus.Validated))
            throw new InvalidOperationException("Only draft or validated journals can be cancelled.");
        Status = JournalEntryStatus.Cancelled;
    }

    internal JournalEntry Compensate(Guid id, DateOnly date)
    {
        if (Status != JournalEntryStatus.Posted || ReversesJournalId is not null)
            throw new InvalidOperationException("Only an original posted journal can be reversed once.");
        if (id == Guid.Empty || id == Id) throw new ArgumentException("A distinct reversal journal UUID is required.");
        var reversal = new JournalEntry(date, $"Reversal of {Id}", SourceModule, SourceDocumentId, LedgerId, $"reversal:{Id:D}", date)
            { Id = id, ReversesJournalId = Id, PostingIntent = PostingIntent };
        foreach (var line in postings.OrderBy(p => p.LineNumber))
            reversal.postings.Add(new Posting(reversal.Id, line.LineNumber, line.AccountId, line.Credit, line.Debit, line.DimensionSetId));
        return reversal;
    }

    internal void ValidateBalance()
    {
        if (postings.Count < 2 || postings.Sum(p => p.Debit) != postings.Sum(p => p.Credit))
            throw new InvalidOperationException("Posting requires at least two lines and equal debits and credits.");
    }
}
