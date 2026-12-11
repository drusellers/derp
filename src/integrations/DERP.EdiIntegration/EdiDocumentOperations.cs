using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore.Storage;
using DERP.EDI;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

public sealed record EdiDocumentSummary(Guid Id, string Direction, Guid? PartnerId, string ContentHash,
    string Source, string? OriginalFilename, DateTimeOffset ReceivedAt, string EnvelopeStatus);
public sealed record EdiDocumentDetail(EdiDocument Document, IReadOnlyList<EdiTransaction> Transactions,
    IReadOnlyList<Guid> IdenticalReceipts);
public sealed record EdiTransactionDetail(EdiTransaction Transaction, IReadOnlyList<EdiProcessingAttempt> Attempts);
public sealed record EdiOrderSource(Guid TransactionId, Guid DocumentId, string BusinessReference);

/// <summary>Company-scoped receipt and inspection. This boundary never creates or approves business orders.</summary>
public sealed class EdiDocumentOperations(EdiDbContext db, PartnerOperations partners, ICurrentActor actor,
    TimeProvider clock, IEventPublisherFactory events)
{
    public const int MaxPayloadBytes = 256_000;

    public async Task<Guid> Receive(byte[] payload, string source, string? originalFilename, CancellationToken ct = default)
    {
        await partners.Require("ReceiveEdiDocument", Guid.Empty, ct);
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length is < 1 or > MaxPayloadBytes)
            throw new ArgumentException("Receive a document between 1 byte and 256 KB.");
        if (string.IsNullOrWhiteSpace(source) || source.Length > 100 || source.Any(char.IsControl))
            throw new ArgumentException("Supply a source label up to 100 characters.");
        if (originalFilename?.Length > 255 || originalFilename?.Any(char.IsControl) == true)
            throw new ArgumentException("Supply a filename label up to 255 characters, without control characters.");
        var retainedPayload = payload.ToArray();
        var document = new EdiDocument
        {
            RawPayload = retainedPayload, ContentHash = Convert.ToHexString(SHA256.HashData(retainedPayload)),
            Source = source, OriginalFilename = originalFilename, ReceivedAt = clock.GetUtcNow(), ReceivedBy = actor.ActorId
        };
        // Receipt and its event are one committed fact, BEFORE decoding. A crash leaves recoverable evidence.
        await using (var receipt = await db.Database.BeginTransactionAsync(ct))
        {
            db.Documents.Add(document);
            await db.SaveChangesAsync(ct);
            await events.ForModule<DERP.ModuleDeclarations.EdiIntegrationModule>().Publish(receipt.GetDbTransaction(),
                EdiEvents.DocumentReceived, new EventPublication<EdiDocumentReceived>(document.Id,
                    new(document.Id, document.Direction, document.ContentHash, document.Source), document.ReceivedAt,
                    Entities: [new("edi.document", document.Id)]), ct);
            await receipt.CommitAsync(ct);
        }
        await Inspect(document.Id, ct);
        return document.Id;
    }

    public async Task<IReadOnlyList<EdiDocumentSummary>> List(string direction = "Inbound", int take = 100, CancellationToken ct = default)
    {
        await partners.Require("ListEdiDocuments", Guid.Empty, ct);
        if (direction is not ("Inbound" or "Outbound")) throw new ArgumentException("Choose Inbound or Outbound.");
        var rows = await db.Documents.AsNoTracking().Where(x => x.Direction == direction)
            .OrderByDescending(x => x.ReceivedAt).ThenBy(x => x.Id).Take(Math.Clamp(take, 1, 200))
            .Select(x => new EdiDocumentSummary(x.Id, x.Direction, x.PartnerId, x.ContentHash, x.Source,
                x.OriginalFilename, x.ReceivedAt, x.EnvelopeStatus)).ToListAsync(ct);
        foreach (var row in rows) await partners.Require("ReadEdiDocument", row.Id, ct);
        return rows;
    }

    public async Task<EdiDocumentDetail?> Get(Guid id, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiDocument", id, ct);
        var document = await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (document is null) return null;
        var transactions = await db.Transactions.AsNoTracking().Where(x => x.DocumentId == id)
            .OrderBy(x => x.TransactionOrdinal).ToListAsync(ct);
        foreach (var row in transactions)
        {
            await partners.Require("ReadEdiTransaction", row.Id, ct);
            if (row.ResultResourceType == "sales.orders" && row.ResultResourceId is { } orderId)
                await partners.Require("ReadOrder", orderId, ct);
        }
        var receipts = await db.Documents.AsNoTracking().Where(x => x.Id != id && x.ContentHash == document.ContentHash)
            .OrderByDescending(x => x.ReceivedAt).Take(100).Select(x => x.Id).ToListAsync(ct);
        foreach (var receipt in receipts) await partners.Require("ReadEdiDocument", receipt, ct);
        return new(document, transactions, receipts);
    }

    public async Task<EdiTransactionDetail?> GetTransaction(Guid id, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiTransaction", id, ct);
        var row = await db.Transactions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) return null;
        await partners.Require("ReadEdiDocument", row.DocumentId, ct);
        if (row.ResultResourceType == "sales.orders" && row.ResultResourceId is { } orderId)
            await partners.Require("ReadOrder", orderId, ct);
        var attempts = await db.ProcessingAttempts.AsNoTracking().Where(x => x.TransactionId == id)
            .OrderByDescending(x => x.AttemptNumber).Take(100).ToListAsync(ct);
        return new(row, attempts);
    }

    public async Task<IReadOnlyList<EdiOrderSource>> ForSalesOrder(Guid orderId, CancellationToken ct = default)
    {
        await partners.Require("ReadOrder", orderId, ct);
        await partners.Require("ReadEdiOrderSources", orderId, ct);
        var rows = await db.Transactions.AsNoTracking().Where(x => x.ResultResourceType == "sales.orders" && x.ResultResourceId == orderId)
            .OrderBy(x => x.ProcessedAt).Take(100)
            .Select(x => new EdiOrderSource(x.Id, x.DocumentId, x.BusinessReference!)).ToListAsync(ct);
        foreach (var row in rows)
        {
            await partners.Require("ReadEdiTransaction", row.TransactionId, ct);
            await partners.Require("ReadEdiDocument", row.DocumentId, ct);
        }
        return rows;
    }

    /// <summary>Idempotently resumes interrupted receipt inspection. A row lock fences concurrent inspection.</summary>
    public async Task Inspect(Guid id, CancellationToken ct = default)
    {
        await partners.Require("ReceiveEdiDocument", id, ct);
        await partners.Require("ReadEdiDocument", id, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var document = await db.Documents.FromSqlInterpolated($"SELECT * FROM edi.documents WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Document not found.");
        // Refresh a tracked receipt after acquiring the database lock.
        await db.Entry(document).ReloadAsync(ct);
        if (document.EnvelopeStatus != "Received") { await transaction.CommitAsync(ct); return; }
        X12Document parsed;
        try
        {
            parsed = X12Codec.Read(new UTF8Encoding(false, true).GetString(document.RawPayload));
        }
        catch (Exception ex) when (ex is X12Exception or DecoderFallbackException)
        {
            document.EnvelopeStatus = "Invalid";
            document.Diagnostics = Diagnostics(new("invalid-x12-envelope", ex is DecoderFallbackException
                ? "The retained payload is not UTF-8 or ASCII text." : ex.Message));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return;
        }
        static string E(X12Segment segment, int n) => segment.Elements.ElementAtOrDefault(n - 1) ?? "";
        var isa = parsed.Segments[0];
        document.SenderQualifier = E(isa, 5); document.SenderId = E(isa, 6).TrimEnd();
        document.ReceiverQualifier = E(isa, 7); document.ReceiverId = E(isa, 8).TrimEnd();
        document.InterchangeControlNumber = E(isa, 13);
        document.EnvelopeStatus = "Valid";
        var candidates = await db.Partners.AsNoTracking().Where(p =>
            p.Agreement.RemoteQualifier == document.SenderQualifier && p.Agreement.RemoteInterchangeId == document.SenderId &&
            p.Agreement.LocalQualifier == document.ReceiverQualifier && p.Agreement.LocalInterchangeId == document.ReceiverId)
            .Take(2).ToListAsync(ct);
        EdiDiagnostic? diagnostic = candidates.Count switch
        {
            0 => new("unknown-trading-partner", "No partner matches the interchange identifiers."),
            > 1 => new("ambiguous-trading-partner", "Multiple partners match. Explicit partner resolution is required."),
            _ => null
        };
        if (candidates.Count == 1)
        {
            var partner = candidates[0];
            await partners.Require("ReadEdiPartner", partner.Id, ct);
            document.PartnerId = partner.Id;
            if (!partner.IsActive || partner.CustomerId is null)
                diagnostic = new("inactive-or-unlinked-trading-partner", "An active customer-linked agreement is required for inbound orders.");
            else
            {
                try { partner.Profile().Validate(parsed, EdiDirection.Inbound); }
                catch (X12Exception ex) { diagnostic = new("trading-partner-agreement-mismatch", ex.Message); }
            }
        }
        document.Diagnostics = diagnostic is null ? "[]" : Diagnostics(diagnostic);
        X12Segment? group = null;
        var ordinal = 0;
        foreach (var segment in parsed.Segments)
        {
            if (segment.Tag == "GS") group = segment;
            if (segment.Tag != "ST") continue;
            var row = new EdiTransaction
            {
                DocumentId = id, PartnerId = document.PartnerId, TransactionOrdinal = ++ordinal,
                TransactionSetCode = E(segment, 1), TransactionVersion = E(segment, 3) is { Length: > 0 } version ? version : E(group!, 8),
                GroupControlNumber = E(group!, 6), TransactionControlNumber = E(segment, 2)
            };
            var issue = diagnostic;
            if (row.TransactionSetCode != "850")
            {
                row.ProcessingStatus = EdiProcessingStatus.Unsupported;
                issue = new("unsupported-transaction-set", $"Transaction set {row.TransactionSetCode} has no inbound processor.");
            }
            else if (parsed.Segments.Count(x => x.Tag == "ST") != 1 || parsed.Segments.Count(x => x.Tag == "GS") != 1)
            {
                row.ProcessingStatus = EdiProcessingStatus.Unsupported;
                issue = new("unsupported-850-interchange-shape", "850 interpretation currently requires exactly one group and transaction. All transaction identities are retained.");
            }
            else
            {
                try
                {
                    var order = Inbound850.Read(parsed);
                    row.BusinessReference = order.PurchaseOrderNumber;
                    row.ProcessingStatus = issue is null ? EdiProcessingStatus.Received : EdiProcessingStatus.NeedsAttention;
                }
                catch (X12Exception ex)
                {
                    row.ProcessingStatus = EdiProcessingStatus.Unsupported;
                    issue = new("unsupported-850-content", ex.Message);
                }
            }
            db.Transactions.Add(row);
            var now = clock.GetUtcNow();
            db.ProcessingAttempts.Add(new EdiProcessingAttempt
            {
                TransactionId = row.Id, AttemptNumber = 1, StartedAt = now, CompletedAt = now,
                Actor = actor.ActorId, ProcessorKey = "inbound-inspection", ProcessorVersion = "1",
                Outcome = row.ProcessingStatus, Diagnostics = issue is null ? "[]" : Diagnostics(issue)
            });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static string Diagnostics(EdiDiagnostic diagnostic) => JsonSerializer.Serialize(new[] { diagnostic });
}
