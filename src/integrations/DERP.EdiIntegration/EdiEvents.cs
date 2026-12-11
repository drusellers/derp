using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;

namespace DERP.EdiIntegration;

public sealed record EdiDocumentReceived(Guid DocumentId, string Direction, string ContentHash, string Source) : IIntegrationEvent;
public sealed record EdiTransactionProcessed(Guid TransactionId, Guid DocumentId, Guid PartnerId,
    string BusinessReference, string ResourceType, Guid ResourceId, bool Duplicate) : IIntegrationEvent;
public sealed record EdiTransactionFailed(Guid TransactionId, Guid DocumentId, Guid AttemptId, string Code) : IIntegrationEvent;

public static class EdiEvents
{
    public const string DocumentReceived = "derp.edi.document-received.v1";
    public const string TransactionProcessed = "derp.edi.transaction-processed.v1";
    public const string TransactionFailed = "derp.edi.transaction-failed.v1";
    public static IReadOnlyList<ModuleEventDefinition> Definitions { get; } =
    [
        ModuleEvent.Publishes<EdiDocumentReceived>(DocumentReceived, "EDI document received", "Exact source evidence was retained; not business acceptance.",
            "edi.document", ["edi.document"]),
        ModuleEvent.Publishes<EdiTransactionProcessed>(TransactionProcessed, "EDI transaction processed", "Explicitly reviewed draft created or associated; not approved or fulfilled.",
            "edi.transaction", ["edi.document", "edi.transaction", "oms.sales.order"]),
        ModuleEvent.Publishes<EdiTransactionFailed>(TransactionFailed, "EDI transaction failed", "A retained processing attempt failed or was recovered as interrupted.",
            "edi.transaction", ["edi.document", "edi.transaction"])
    ];
}
