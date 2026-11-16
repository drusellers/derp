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
    Inbound850Order Order, IReadOnlyList<DraftOrderImportLine> Lines, string SourceFingerprint, string ReviewFingerprint);

public sealed class Inbound850Operations(PartnerOperations partners, InventoryDbContext inventory,
    CustomersDbContext customers)
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public async Task<Inbound850Preview> Preview(Guid partnerId, string text, CancellationToken ct = default)
    {
        if (text.Length > 256_000) throw new ArgumentException("Upload an X12 document up to 256 KB.");
        await partners.Require("ImportEdiSalesOrder", partnerId, ct);
        var partner = await partners.Get(partnerId, ct) ?? throw new ArgumentException("Choose a saved trading partner.");
        if (!partner.IsActive || partner.CustomerId is not { } customerId)
            throw new ArgumentException("Choose an active customer-linked trading partner.");
        await partners.Require("ReadCustomer", customerId, ct);
        var customer = await customers.Customers.AsNoTracking().SingleAsync(c => c.Id == customerId, ct);
        if (!customer.IsActive) throw new ArgumentException("The linked customer is inactive.");
        var document = X12Codec.Read(text);
        partner.Profile().Validate(document, EdiDirection.Inbound);
        var order = Inbound850.Read(document);
        List<DraftOrderImportLine> lines = [];
        foreach (var line in order.Lines)
        {
            var item = await inventory.Items.AsNoTracking().SingleOrDefaultAsync(i => i.Number == line.SellerItemNumber, ct)
                ?? throw new ArgumentException($"Line {line.Number}: VP item '{line.SellerItemNumber}' does not match a DERP item number.");
            await partners.Require("ReadItem", item.Id, ct);
            var unit = item.StockingUnit switch { "M" => "MR", "L" => "LT", _ => item.StockingUnit };
            if (line.Unit != unit) throw new ArgumentException($"Line {line.Number}: unit {line.Unit} does not match {item.Number}'s stocking unit {unit}. No conversions are supported.");
            lines.Add(new(item.Id, item.Number, item.StockingUnit, line.Quantity, line.UnitPrice));
        }
        _ = SalesAccounting.ValidateImportedLines(lines);
        var sourceHash = Hash(X12Codec.Write(document));
        var reviewHash = Hash(JsonSerializer.Serialize(new { partner.Id, partner.Version, customerId, sourceHash, lines }));
        return new(partner.Id, partner.Version, customerId, customer.Number + " · " + customer.Name, order, lines, sourceHash, reviewHash);
    }

    public async Task<Guid> Create(SalesAccounting sales, Guid partnerId, string text, string expectedReview, CancellationToken ct = default)
    {
        var preview = await Preview(partnerId, text, ct);
        if (preview.ReviewFingerprint != expectedReview)
            throw new ArgumentException("Setup or item resolution changed. Upload and review the document again.");
        // Same partner + exact business PO reference is always the same command, even with a new envelope.
        var key = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { partnerId, preview.Order.PurchaseOrderNumber })));
        var commandId = new Guid(key.AsSpan(0, 16));
        return await sales.CreateImportedDraft(commandId, preview.CustomerId, preview.Order.Date,
            preview.Order.PurchaseOrderNumber, preview.SourceFingerprint, preview.Lines, async (context, token) =>
            {
                await partners.Require("ImportEdiSalesOrder", partnerId, token);
                await using var current = new EdiDbContext(new DbContextOptionsBuilder<EdiDbContext>()
                    .UseNpgsql(context.Database.GetDbConnection(), pg => pg.UseParadeDb()).Options);
                await current.Database.UseTransactionAsync(context.Database.CurrentTransaction!.GetDbTransaction(), token);
                var partner = await current.Partners.FromSqlInterpolated($"SELECT * FROM edi.partners WHERE id = {partnerId} FOR UPDATE")
                    .AsNoTracking().SingleAsync(token);
                if (partner.Version != preview.PartnerVersion || !partner.IsActive || partner.CustomerId != preview.CustomerId)
                    throw new ArgumentException("The partner changed. Upload and review again.");
            }, ct);
    }
}
