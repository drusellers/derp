using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.EDI;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

public sealed class PartnerOperations(EdiDbContext db, VendorsDbContext vendors, IOperationAuthorizer authorizer)
{
    public async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct))
            throw new UnauthorizedAccessException("This EDI operation is not permitted.");
    }

    public async Task<IReadOnlyList<PartnerEnrollment>> List(CancellationToken ct = default)
    {
        await Require("ListEdiPartners", Guid.Empty, ct);
        var rows = await db.Partners.AsNoTracking().OrderBy(p => p.Code).Take(200).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadEdiPartner", row.Id, ct);
        return rows;
    }

    public async Task<PartnerEnrollment?> Get(Guid id, CancellationToken ct = default)
    {
        await Require("ReadEdiPartner", id, ct);
        return await db.Partners.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<PartnerEnrollment?> ForVendor(Guid vendorId, CancellationToken ct = default)
    {
        await Require("ReadVendor", vendorId, ct);
        var row = await db.Partners.AsNoTracking().SingleOrDefaultAsync(p => p.VendorId == vendorId, ct);
        if (row is not null) await Require("ReadEdiPartner", row.Id, ct);
        return row;
    }

    public async Task<PartnerEnrollment?> ForCustomer(Guid customerId, CancellationToken ct = default)
    {
        await Require("ReadCustomer", customerId, ct);
        var row = await db.Partners.AsNoTracking().SingleOrDefaultAsync(p => p.CustomerId == customerId, ct);
        if (row is not null) await Require("ReadEdiPartner", row.Id, ct);
        return row;
    }

    public async Task<PartnerEnrollment> Save(TradingPartner profile, Guid expectedVersion, Guid vendorId, bool active,
        CancellationToken ct = default)
    {
        await Require("MaintainEdiPartner", profile.Id, ct);
        await Require("ReadEdiPartner", profile.Id, ct);
        await Require("ReadVendor", vendorId, ct);
        var row = await db.Partners.SingleOrDefaultAsync(p => p.Id == profile.Id, ct);
        if ((row?.Version ?? Guid.Empty) != expectedVersion)
            throw new DbUpdateConcurrencyException("This partner changed. Reload before saving.");
        var vendor = await vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Id == vendorId, ct)
            ?? throw new ArgumentException("Choose an existing vendor.");
        if (row?.VendorId != vendorId && !vendor.IsActive)
            throw new ArgumentException("Choose an active vendor for new enrollment.");
        if (await db.Partners.AnyAsync(p => p.Id != profile.Id && p.VendorId == vendorId, ct))
            throw new ArgumentException("This vendor already has a trading partner profile. Edit that profile instead.");
        if (row?.CustomerId is not null) throw new ArgumentException("A customer profile cannot become a vendor profile.");
        if (row is null) { row = new(profile, vendorId, active); db.Add(row); }
        else row.Update(profile, vendorId, active);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<PartnerEnrollment> SaveCustomer(TradingPartner profile, Guid expectedVersion, Guid customerId,
        bool active, DERP.Customers.CustomersDbContext customers, CancellationToken ct = default)
    {
        await Require("MaintainEdiPartner", profile.Id, ct);
        await Require("ReadEdiPartner", profile.Id, ct);
        await Require("ReadCustomer", customerId, ct);
        var row = await db.Partners.SingleOrDefaultAsync(p => p.Id == profile.Id, ct);
        if ((row?.Version ?? Guid.Empty) != expectedVersion)
            throw new DbUpdateConcurrencyException("This partner changed. Reload before saving.");
        var customer = await customers.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == customerId, ct)
            ?? throw new ArgumentException("Choose an existing customer.");
        if (row?.CustomerId != customerId && !customer.IsActive)
            throw new ArgumentException("Choose an active customer for new enrollment.");
        if (await db.Partners.AnyAsync(p => p.Id != profile.Id && p.CustomerId == customerId, ct))
            throw new ArgumentException("This customer already has a trading partner profile.");
        if (row is null) { row = new(profile, null, active); db.Add(row); }
        row.UpdateCustomer(profile, customerId, active);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<int> Import(LegacyCatalog catalog, string expectedFingerprint, CancellationToken ct = default)
    {
        await Require("ImportEdiPartners", Guid.Empty, ct);
        var batch = catalog.Read();
        if (batch.Fingerprint != expectedFingerprint) throw new InvalidOperationException("The local catalog changed. Preview the import again.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var count = 0;
        foreach (var legacy in batch.Rows)
        {
            await Require("MaintainEdiPartner", legacy.Partner.Id, ct);
            var fingerprint = LegacyCatalog.RowFingerprint(legacy);
            var code = legacy.Partner.Code.ToUpperInvariant();
            var current = await db.Partners.SingleOrDefaultAsync(p => p.Id == legacy.Partner.Id || p.Code == code, ct);
            if (current is not null)
            {
                if (current.Id == legacy.Partner.Id && current.VendorId is null && current.CustomerId is null && current.LegacyFingerprint == fingerprint) continue;
                throw new ArgumentException($"Profile '{legacy.Partner.Code}' conflicts with database setup. Resolve it manually; nothing was imported.");
            }
            var row = new PartnerEnrollment(legacy.Partner, null, legacy.IsActive);
            row.StampLegacy(fingerprint, legacy.UpdatedAt, legacy.UpdatedBy);
            db.Add(row); count++;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return count;
    }
}

public sealed record LegacyBatch(string Fingerprint, IReadOnlyList<TradingPartnerEnrollment> Rows);

/// <summary>Reads only the configured server catalog, never writes or accepts a client path.</summary>
public sealed class LegacyCatalog(string directory)
{
    private const int MaxBytes = 1_000_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public LegacyBatch Read()
    {
        try { return ReadCatalog(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new ArgumentException("The server could not read its local EDI catalog. Check storage access."); }
    }

    private LegacyBatch ReadCatalog()
    {
        var path = Path.Combine(directory, "partners.json");
        if (!File.Exists(path)) throw new ArgumentException("No local partner catalog exists on this server.");
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new ArgumentException("The local catalog exceeds the one-megabyte import limit.");
        var bytes = new byte[MaxBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var read = stream.Read(bytes, length, bytes.Length - length);
            if (read == 0) break;
            length += read;
        }
        if (length > MaxBytes) throw new ArgumentException("The local catalog exceeds the one-megabyte import limit.");
        var content = bytes.AsSpan(0, length);
        List<TradingPartnerEnrollment> rows;
        try { rows = JsonSerializer.Deserialize<List<TradingPartnerEnrollment>>(content, Json) ?? throw new JsonException(); }
        catch (JsonException) { throw new ArgumentException("The local partner catalog is invalid JSON."); }
        if (rows.Count > 200 || rows.Any(r => r is null || r.Partner is null || string.IsNullOrWhiteSpace(r.UpdatedBy)))
            throw new ArgumentException("The local catalog must contain at most 200 valid enrollments with save provenance.");
        foreach (var row in rows) _ = new PartnerEnrollment(row.Partner, null, row.IsActive);
        if (rows.Select(r => r.Partner.Id).Distinct().Count() != rows.Count ||
            rows.Select(r => r.Partner.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count)
            throw new ArgumentException("The local catalog contains duplicate profile identities or codes.");
        return new(Convert.ToHexString(SHA256.HashData(content)), rows);
    }
    public static string RowFingerprint(TradingPartnerEnrollment row) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(row, Json))));
}
