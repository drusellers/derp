using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

internal static class EdiDocumentModel
{
    internal static void Configure(ModelBuilder model)
    {
        var d = model.Entity<EdiDocument>();
        d.ToTable("documents", t =>
        {
            t.HasCheckConstraint("ck_edi_document_direction", "direction IN ('Inbound', 'Outbound')");
            t.HasCheckConstraint("ck_edi_document_envelope", "envelope_status IN ('Received', 'Valid', 'Invalid')");
            t.HasCheckConstraint("ck_edi_document_hash", "length(content_hash) = 64");
        });
        d.HasKey(x => x.Id);
        d.Property(x => x.Id).ValueGeneratedNever();
        d.Property(x => x.RawPayload).HasColumnType("bytea");
        d.Property(x => x.Diagnostics).HasColumnType("jsonb");
        d.HasOne<PartnerEnrollment>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        // Hash and controls are lookup identities, not timeless uniqueness constraints.
        d.HasIndex(x => x.ContentHash);
        d.HasIndex(x => new { x.Direction, x.ReceivedAt });
        d.HasIndex(x => new { x.PartnerId, x.Direction, x.InterchangeControlNumber });
        var t = model.Entity<EdiTransaction>();
        t.ToTable("transactions", table =>
        {
            table.HasCheckConstraint("ck_edi_transaction_review", "(review_fingerprint IS NULL AND review_expires_at IS NULL AND reviewed_by IS NULL) OR (review_fingerprint IS NOT NULL AND review_expires_at IS NOT NULL AND reviewed_by IS NOT NULL AND processing_status IN ('ReadyForReview', 'Processing'))");
            table.HasCheckConstraint("ck_edi_transaction_ordinal", "transaction_ordinal > 0");
            table.HasCheckConstraint("ck_edi_transaction_status", "processing_status IN ('Received', 'Validated', 'ReadyForReview', 'NeedsAttention', 'Processing', 'Processed', 'Failed', 'Invalid', 'Unsupported')");
            table.HasCheckConstraint("ck_edi_transaction_result", "(processing_status = 'Processed' AND result_resource_type IS NOT NULL AND result_resource_id IS NOT NULL AND processed_at IS NOT NULL) OR (processing_status <> 'Processed' AND result_resource_type IS NULL AND result_resource_id IS NULL AND processed_at IS NULL)");
        });
        t.HasKey(x => x.Id);
        t.Property(x => x.Id).ValueGeneratedNever();
        t.HasOne<EdiDocument>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne<PartnerEnrollment>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        t.HasIndex(x => new { x.DocumentId, x.TransactionOrdinal }).IsUnique();
        t.HasIndex(x => new { x.ProcessingStatus, x.Id });
        t.HasIndex(x => new { x.PartnerId, x.BusinessReference });
        t.HasIndex(x => new { x.ResultResourceType, x.ResultResourceId });
        t.HasIndex(x => new { x.PartnerId, x.GroupControlNumber, x.TransactionControlNumber });
        var a = model.Entity<EdiProcessingAttempt>();
        a.ToTable("processing_attempts", table =>
        {
            table.HasCheckConstraint("ck_edi_attempt_number", "attempt_number > 0");
            table.HasCheckConstraint("ck_edi_attempt_completion", "(completed_at IS NULL AND outcome = 'Started') OR (completed_at IS NOT NULL AND completed_at >= started_at AND outcome <> 'Started')");
        });
        a.HasKey(x => x.Id);
        a.Property(x => x.Id).ValueGeneratedNever();
        a.Property(x => x.Diagnostics).HasColumnType("jsonb");
        a.HasOne<EdiTransaction>().WithMany().HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict);
        a.HasIndex(x => new { x.TransactionId, x.AttemptNumber }).IsUnique();
        a.HasIndex(x => x.StartedAt);
        a.HasIndex(x => x.TransactionId).IsUnique().HasFilter("completed_at IS NULL");
        foreach (var type in new[] { d.Metadata, t.Metadata, a.Metadata })
            foreach (var property in type.GetProperties())
                property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
    }
}
