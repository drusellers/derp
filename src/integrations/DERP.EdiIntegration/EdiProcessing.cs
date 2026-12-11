using System.Text.Json;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

public sealed class EdiProcessingException(string code, string message, Guid? relatedResourceId = null) : InvalidOperationException(message)
{
    public string Code { get; } = code;
    public Guid? RelatedResourceId { get; } = relatedResourceId;
    public EdiReferenceContext? Reference { get; init; }
}

public sealed record EdiTransactionContext(EdiDocument Document, EdiTransaction Transaction);
public sealed record EdiProcessingApproval(string ReviewFingerprint, bool Confirmed);
public sealed record EdiProcessingResult(string ResourceType, Guid ResourceId, bool Duplicate);
public sealed record EdiProcessorPreview(string ReviewFingerprint, string BusinessFingerprint, string SourceFingerprint,
    Guid CustomerId, string CustomerLabel, DateOnly Date, string BusinessReference,
    IReadOnlyList<DraftOrderImportLine> Lines, JsonElement Interpreted, IReadOnlyList<string> Notices,
    EdiResolvedAddresses? Addresses = null, IReadOnlyList<EdiReferenceEvidence>? ReferenceEvidence = null);
public sealed record EdiProcessingPreview(Guid TransactionId, Guid DocumentId, EdiProcessorPreview? Data,
    string? ReviewFingerprint, DateTimeOffset? ExpiresAt, IReadOnlyList<EdiDiagnostic> Diagnostics, Guid? ExistingOrderId = null);

/// <summary>Code-owned processors; hosts cannot choose a CLR handler or bypass review. Sales is supplied using
/// the existing imported-draft host convention. Completion must enlist in the business operation's transaction.</summary>
public interface IInboundEdiProcessor
{
    string TransactionSetCode { get; }
    string ProcessorKey { get; }
    string ProcessorVersion { get; }
    Task<EdiProcessorPreview> PreviewAsync(EdiTransactionContext context, DbContext transaction, CancellationToken ct);
    Task<EdiProcessingResult> ProcessAsync(SalesAccounting sales, EdiTransactionContext context, EdiProcessorPreview preview,
        Func<DbContext, EdiProcessingResult, CancellationToken, Task> complete, CancellationToken ct);
}
