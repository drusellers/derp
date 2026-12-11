namespace DERP.EdiIntegration;

public static class EdiProcessingStatus
{
    public const string Received = "Received";
    public const string Validated = "Validated";
    public const string ReadyForReview = "ReadyForReview";
    public const string NeedsAttention = "NeedsAttention";
    public const string Processing = "Processing";
    public const string Processed = "Processed";
    public const string Failed = "Failed";
    public const string Invalid = "Invalid";
    public const string Unsupported = "Unsupported";
}

public sealed record EdiReferenceContext(string? Qualifier, string? ExternalIdentifier, string? LocationRole = null, string? LineNumber = null);
public sealed record EdiDiagnostic(string Code, string Message, EdiReferenceContext? Reference = null);

/// <summary>One retained physical receipt, including identical retransmissions. Never canonicalize RawPayload.</summary>
public sealed class EdiDocument
{
    public Guid Id { get; internal set; } = Guid.NewGuid();
    public string Direction { get; internal set; } = "Inbound";
    public Guid? PartnerId { get; internal set; }
    public byte[] RawPayload { get; internal set; } = [];
    public string ContentHash { get; internal set; } = "";
    public string Source { get; internal set; } = "";
    public string? OriginalFilename { get; internal set; }
    public DateTimeOffset ReceivedAt { get; internal set; }
    public string ReceivedBy { get; internal set; } = "";
    public string? SenderQualifier { get; internal set; }
    public string? SenderId { get; internal set; }
    public string? ReceiverQualifier { get; internal set; }
    public string? ReceiverId { get; internal set; }
    public string? InterchangeControlNumber { get; internal set; }
    public string EnvelopeStatus { get; internal set; } = "Received";
    public string Diagnostics { get; internal set; } = "[]";
}

public sealed class EdiTransaction
{
    public Guid Id { get; internal set; } = Guid.NewGuid();
    public Guid DocumentId { get; internal set; }
    public Guid? PartnerId { get; internal set; }
    public string TransactionSetCode { get; internal set; } = "";
    public string TransactionVersion { get; internal set; } = "";
    public string GroupControlNumber { get; internal set; } = "";
    public string TransactionControlNumber { get; internal set; } = "";
    public int TransactionOrdinal { get; internal set; }
    public string? BusinessReference { get; internal set; }
    public string? BusinessFingerprint { get; internal set; }
    public string? ReviewFingerprint { get; internal set; }
    public DateTimeOffset? ReviewExpiresAt { get; internal set; }
    public string? ReviewedBy { get; internal set; }
    public string ProcessingStatus { get; internal set; } = EdiProcessingStatus.Received;
    public string? ResultResourceType { get; internal set; }
    public Guid? ResultResourceId { get; internal set; }
    public DateTimeOffset? ProcessedAt { get; internal set; }
}

public sealed class EdiProcessingAttempt
{
    public Guid Id { get; internal set; } = Guid.NewGuid();
    public Guid TransactionId { get; internal set; }
    public int AttemptNumber { get; internal set; }
    public DateTimeOffset StartedAt { get; internal set; }
    public DateTimeOffset? CompletedAt { get; internal set; }
    public string Actor { get; internal set; } = "";
    public string ProcessorKey { get; internal set; } = "";
    public string ProcessorVersion { get; internal set; } = "";
    public string Outcome { get; internal set; } = "Started";
    public string Diagnostics { get; internal set; } = "[]";
}
