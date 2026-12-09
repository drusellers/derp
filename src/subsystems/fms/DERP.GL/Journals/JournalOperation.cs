using DERP.Data;
using DERP.Abstractions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DERP.GL;

public sealed class JournalOperation : Entity<Guid>
{
    private JournalOperation() { }
    internal JournalOperation(Guid id, Guid journalId, JournalEntry result, string operation, string request,
        string actor, DateTimeOffset at, string reason, DecisionEvaluation evaluation)
    {
        Id = id; JournalId = journalId; ResultJournalId = result.Id; Operation = operation;
        Request = JsonSerializer.Serialize(new { Input = JsonSerializer.Deserialize<JsonElement>(request), Decision = evaluation }); Actor = actor; OccurredAt = at; Reason = reason; ResultingVersion = result.Version;
        ResultStatus = result.Status;
    }
    public DecisionEvaluation Evaluation => JsonSerializer.Deserialize<DecisionEvaluation>(JsonSerializer.Deserialize<JsonElement>(Request).GetProperty("Decision"))!;
    public Guid JournalId { get; private set; }
    public Guid ResultJournalId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public DateTimeOffset OccurredAt { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid ResultingVersion { get; private set; }
    public JournalEntryStatus ResultStatus { get; private set; }
}

internal sealed class JournalOperationConfiguration : IEntityTypeConfiguration<JournalOperation>
{
    public void Configure(EntityTypeBuilder<JournalOperation> b)
    {
        GlColumns.Configure(b);
        b.Ignore(e => e.Evaluation);
        b.ToTable("journal_operations", t =>
        {
            t.HasCheckConstraint("ck_journal_operations_actor", "btrim(actor) <> '' AND btrim(reason) <> ''");
            t.HasCheckConstraint("ck_journal_operations_verb", "operation IN ('Create','CreateAdjustment','Append','Validate','Post','Cancel','Reverse')");
        });
        b.Property(e => e.JournalId).HasColumnName("journal_id");
        b.Property(e => e.ResultJournalId).HasColumnName("result_journal_id");
        b.Property(e => e.Operation).HasColumnName("operation").HasMaxLength(20);
        b.Property(e => e.Request).HasColumnName("request").HasColumnType("jsonb");
        b.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(200);
        b.Property(e => e.OccurredAt).HasColumnName("occurred_at");
        b.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500);
        b.Property(e => e.ResultingVersion).HasColumnName("resulting_version");
        b.Property(e => e.ResultStatus).HasColumnName("result_status").HasConversion<string>().HasMaxLength(20);
        b.HasOne<JournalEntry>().WithMany().HasForeignKey(e => e.JournalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasForeignKey(e => e.ResultJournalId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(e => new { e.JournalId, e.OccurredAt });
    }
}
