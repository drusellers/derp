using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.EDI;
using DERP.Inventory;
using DERP.Customers;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.EdiIntegration;

public sealed record Inbound850Preview(Guid PartnerId, Guid PartnerVersion, Guid CustomerId, string CustomerLabel,
    Inbound850Order Order, IReadOnlyList<DraftOrderImportLine> Lines, string SourceFingerprint, string ReviewFingerprint,
    EdiResolvedAddresses? Addresses = null, IReadOnlyList<EdiReferenceEvidence>? ReferenceEvidence = null);

public sealed class Inbound850Operations(PartnerOperations partners, InventoryDbContext inventory,
    CustomersDbContext customers, EdiDbContext references)
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public async Task<Inbound850Preview> Preview(Guid partnerId, string text, CancellationToken ct = default)
    {
        await partners.Require("ImportEdiSalesOrder", partnerId, ct);
        var partner = await partners.Get(partnerId, ct) ?? throw new ArgumentException("Choose a saved trading partner.");
        return await Resolve(partner, text, inventory, customers, references, false, false, ct);
    }

    // Trusted integration seam: all source checks use and lock the caller's actual transaction.
    internal async Task<Inbound850Preview> PreviewInTransaction(DbContext context, Guid partnerId, string text,
        CancellationToken ct, bool structured = true)
    {
        await partners.Require("ImportEdiSalesOrder", partnerId, ct);
        await partners.Require("ReadEdiPartner", partnerId, ct);
        var connection = context.Database.GetDbConnection();
        var transaction = context.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("Source review requires the caller transaction.");
        await using var edi = new EdiDbContext(new DbContextOptionsBuilder<EdiDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await using var items = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await using var parties = new CustomersDbContext(new DbContextOptionsBuilder<CustomersDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await edi.Database.UseTransactionAsync(transaction, ct);
        await items.Database.UseTransactionAsync(transaction, ct);
        await parties.Database.UseTransactionAsync(transaction, ct);
        var partner = await edi.Partners.FromSqlInterpolated($"SELECT * FROM edi.partners WHERE id = {partnerId} FOR UPDATE")
            .AsNoTracking().SingleOrDefaultAsync(ct) ?? throw new EdiProcessingException("unknown-trading-partner", "The enrolled partner no longer exists.");
        return await Resolve(partner, text, items, parties, edi, true, structured, ct);
    }

    private async Task<Inbound850Preview> Resolve(PartnerEnrollment partner, string text, InventoryDbContext items,
        CustomersDbContext parties, EdiDbContext referenceDb, bool locked, bool structured, CancellationToken ct)
    {
        Exception Error(string code, string message) => structured ? new EdiProcessingException(code, message) : new ArgumentException(message);
        if (text.Length > 256_000) throw Error("document-too-large", "Upload an X12 document up to 256 KB.");
        if (!partner.IsActive || partner.CustomerId is not { } customerId)
            throw Error("inactive-or-unlinked-trading-partner", "Choose an active customer-linked trading partner.");
        await partners.Require("ReadCustomer", customerId, ct);
        var customer = locked
            ? await parties.Customers.FromSqlInterpolated($"SELECT * FROM customers.customers WHERE id = {customerId} FOR SHARE").AsNoTracking().SingleAsync(ct)
            : await parties.Customers.AsNoTracking().SingleAsync(c => c.Id == customerId, ct);
        if (!customer.IsActive) throw Error("inactive-customer", "The linked customer is inactive.");
        var document = X12Codec.Read(text);
        try { partner.Profile().Validate(document, EdiDirection.Inbound); }
        catch (X12Exception ex) when (structured) { throw new EdiProcessingException("trading-partner-agreement-mismatch", ex.Message); }
        var order = Inbound850.Read(document);
        var resolved = await InboundReferenceResolution.Resolve(partner.Id, customerId, order, referenceDb, items, parties, partners, locked, structured, ct);
        var lines = resolved.Lines;
        _ = SalesAccounting.ValidateImportedLines(lines);
        order = order with { Notices = order.Notices.Concat(resolved.Notices).ToArray() };
        var sourceHash = Hash(X12Codec.Write(document));
        var reviewHash = Hash(JsonSerializer.Serialize(new { partner.Id, partner.Version, customerId,
            CustomerVersion = customer.Version, sourceHash, lines, ReferenceVersions = resolved.Versions, resolved.Addresses, ReferenceEvidence = resolved.Evidence }));
        return new(partner.Id, partner.Version, customerId, customer.Number + " · " + customer.Name, order, lines, sourceHash, reviewHash, resolved.Addresses, resolved.Evidence);
    }

    internal static Guid CommandId(Guid partnerId, string purchaseOrderNumber)
    {
        // Preserve the exact legacy serialized property names and PO comparison semantics.
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { partnerId, PurchaseOrderNumber = purchaseOrderNumber })));
        return new Guid(key.AsSpan(0, 16));
    }

    public async Task<Guid> Create(SalesAccounting sales, Guid partnerId, string text, string expectedReview, CancellationToken ct = default)
    {
        var preview = await Preview(partnerId, text, ct);
        if (preview.ReviewFingerprint != expectedReview)
            throw new ArgumentException("Setup or item resolution changed. Upload and review the document again.");
        return await sales.CreateImportedDraft(CommandId(partnerId, preview.Order.PurchaseOrderNumber), preview.CustomerId, preview.Order.Date,
            preview.Order.PurchaseOrderNumber, preview.SourceFingerprint, preview.Lines, preview.Addresses?.ToImport(), async (context, token) =>
            {
                var current = await PreviewInTransaction(context, partnerId, text, token, structured: false);
                if (current.ReviewFingerprint != preview.ReviewFingerprint)
                    throw new ArgumentException("Setup or item resolution changed. Upload and review the document again.");
            }, ct);
    }
}
