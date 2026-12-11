using System.Text;
using System.Globalization;
using System.Text.Json;
using DERP.EDI;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

public sealed class Inbound850Processor(Inbound850Operations imports) : IInboundEdiProcessor
{
    public string TransactionSetCode => "850";
    public string ProcessorKey => "inbound-850";
    public string ProcessorVersion => "2";

    public async Task<EdiProcessorPreview> PreviewAsync(EdiTransactionContext context, DbContext transaction, CancellationToken ct)
    {
        if (context.Transaction.PartnerId is not { } partnerId)
        {
            var diagnostics = JsonSerializer.Deserialize<EdiDiagnostic[]>(context.Document.Diagnostics) ?? [];
            var ambiguous = diagnostics.Any(d => d.Code == "ambiguous-trading-partner");
            throw new EdiProcessingException(ambiguous ? "ambiguous-trading-partner" : "unknown-trading-partner",
                "Explicitly resolve the trading partner before reviewing this transaction. No partner is guessed.");
        }
        var text = new UTF8Encoding(false, true).GetString(context.Document.RawPayload);
        Inbound850Preview import;
        try { import = await imports.PreviewInTransaction(transaction, partnerId, text, ct); }
        catch (X12Exception ex) { throw new EdiProcessingException("unsupported-850-content", ex.Message); }
        // Every non-envelope segment participates, including informational instructions not yet applied to Sales.
        // Formatting, ISA/GS/ST controls and transport timestamps do not define the business instruction.
        static string Decimal(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
        var body = BusinessBody(text);
        var lines = import.Lines.Select(l => new { l.ItemId, l.StockingUnit, Quantity = Decimal(l.Quantity), UnitPrice = Decimal(l.UnitPrice) });
        // Keep increment-2 hashes byte-for-byte for orders without resolved addresses.
        var content = import.Addresses is null
            ? JsonSerializer.Serialize(new { Version = "850-business-v1", Segments = body, import.CustomerId, Lines = lines })
            : JsonSerializer.Serialize(new { Version = "850-business-v1", Segments = body, import.CustomerId, Lines = lines,
                Addresses = new { ShipTo = import.Addresses.ShipTo is { } ship ? new { ship.Id, ship.Address } : null,
                    BillTo = import.Addresses.BillTo is { } bill ? new { bill.Id, bill.Address } : null } });
        var fingerprint = Inbound850Operations.Hash(content);
        return new(import.ReviewFingerprint, fingerprint, import.SourceFingerprint, import.CustomerId, import.CustomerLabel,
            import.Order.Date, import.Order.PurchaseOrderNumber, import.Lines, JsonSerializer.SerializeToElement(import.Order), import.Order.Notices, import.Addresses, import.ReferenceEvidence);
    }

    internal static JsonElement BusinessBody(string text)
    {
        var document = X12Codec.Read(text);
        var order = Inbound850.Read(document);
        return JsonSerializer.SerializeToElement(document.Segments.Where(s => s.Tag is not ("ISA" or "IEA" or "GS" or "GE" or "ST" or "SE"))
            .Select(segment =>
            {
                var elements = segment.Elements.ToList();
                if (segment.Tag == "PO1")
                {
                    var line = order.Lines.Single(l => l.Number == elements[0]);
                    elements[1] = line.Quantity.ToString("G29", CultureInfo.InvariantCulture);
                    elements[3] = line.UnitPrice.ToString("G29", CultureInfo.InvariantCulture);
                }
                while (elements.Count > 0 && elements[^1] == "") elements.RemoveAt(elements.Count - 1);
                return new { segment.Tag, Elements = elements };
            }));
    }

    public async Task<EdiProcessingResult> ProcessAsync(SalesAccounting sales, EdiTransactionContext context,
        EdiProcessorPreview preview, Func<DbContext, EdiProcessingResult, CancellationToken, Task> complete, CancellationToken ct)
    {
        var commandId = Inbound850Operations.CommandId(context.Transaction.PartnerId!.Value, preview.BusinessReference);
        var result = new EdiProcessingResult("sales.orders", commandId, false);
        // Do not alter legacy receipt fingerprints. Only newly created durable imports use the versioned business hash.
        await sales.CreateImportedDraft(commandId, preview.CustomerId, preview.Date, preview.BusinessReference,
            "edi-business-v1:" + preview.BusinessFingerprint, preview.Lines, preview.Addresses?.ToImport(), async (database, token) =>
            {
                var current = await PreviewAsync(context, database, token);
                if (current.ReviewFingerprint != preview.ReviewFingerprint || current.BusinessFingerprint != preview.BusinessFingerprint)
                    throw new EdiProcessingException("stale-processing-review", "Reviewed setup or item resolution changed. Generate a fresh preview.");
                // Sales owns commit/rollback. State, result, attempt and EDI event are written in that SAME transaction.
                // The deterministic result UUID is known before the draft is inserted; nothing is visible until commit.
                await complete(database, result, token);
            }, ct);
        return result;
    }
}
