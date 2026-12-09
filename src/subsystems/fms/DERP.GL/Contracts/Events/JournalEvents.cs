using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;

namespace DERP.GL;

public sealed record JournalFact(Guid JournalId, Guid LedgerId, Guid LegalEntityId, DateOnly OccurrenceDate,
    DateOnly AccountingDate, string Currency, decimal Debit, decimal Credit, string? SourceModule,
    string? SourceDocumentId, string SourceEffect, Guid? ReversesJournalId) : IIntegrationEvent;

public static class JournalEvents
{
    public const string Posted = "derp.fms.gl.journal-posted.v1";
    public const string Reversed = "derp.fms.gl.journal-reversed.v1";
    public const string Cancelled = "derp.fms.gl.journal-cancelled.v1";
    public static IReadOnlyList<ModuleEventDefinition> Definitions { get; } = Array.AsReadOnly(new[] { Posted, Reversed, Cancelled }
        .Select(type => ModuleEvent.Publishes<JournalFact>(type, type.Split('.')[3],
            "An immutable GL lifecycle fact. A reversal links a new compensating journal; it never edits the original books.",
            "fms.gl.journal", ["fms.gl.journal", "fms.gl.ledger", "fms.gl.legal-entity"])).ToArray());
}
