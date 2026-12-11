using DERP.Customers;
using DERP.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DERP.EdiIntegration;

/// <summary>Exact, versioned configuration. Parent locks also fence absent-reference inserts during source validation.</summary>
public sealed class PartnerReferenceOperations(EdiDbContext db, PartnerOperations partners, InventoryDbContext inventory, CustomersDbContext customers)
{
    public async Task<IReadOnlyList<PartnerItemReference>> Items(Guid partnerId, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiReferences", partnerId, ct);
        _ = await partners.Get(partnerId, ct) ?? throw new KeyNotFoundException("Trading partner not found.");
        var rows = await db.ItemReferences.AsNoTracking().Where(x => x.PartnerId == partnerId).OrderBy(x => x.Qualifier).ThenBy(x => x.ExternalIdentifier).Take(1000).ToListAsync(ct);
        foreach (var row in rows) await partners.Require("ReadItem", row.ItemId, ct);
        return rows;
    }

    public async Task<IReadOnlyList<PartnerLocationReference>> Locations(Guid partnerId, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiReferences", partnerId, ct);
        _ = await partners.Get(partnerId, ct) ?? throw new KeyNotFoundException("Trading partner not found.");
        var rows = await db.LocationReferences.AsNoTracking().Where(x => x.PartnerId == partnerId).OrderBy(x => x.LocationRole).ThenBy(x => x.ExternalIdentifier).Take(1000).ToListAsync(ct);
        foreach (var row in rows)
        {
            await partners.Require("ReadCustomer", row.CustomerId, ct);
            await partners.Require("ReadCustomerAddress", (row.ShipToId ?? row.BillToId)!.Value, ct);
        }
        return rows;
    }

    public async Task<PartnerItemReference?> GetItem(Guid partnerId, Guid id, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiReferences", partnerId, ct);
        _ = await partners.Get(partnerId, ct) ?? throw new KeyNotFoundException("Trading partner not found.");
        var row = await db.ItemReferences.AsNoTracking().SingleOrDefaultAsync(x => x.PartnerId == partnerId && x.Id == id, ct);
        if (row is not null) await partners.Require("ReadItem", row.ItemId, ct);
        return row;
    }

    public async Task<PartnerLocationReference?> GetLocation(Guid partnerId, Guid id, CancellationToken ct = default)
    {
        await partners.Require("ReadEdiReferences", partnerId, ct);
        _ = await partners.Get(partnerId, ct) ?? throw new KeyNotFoundException("Trading partner not found.");
        var row = await db.LocationReferences.AsNoTracking().SingleOrDefaultAsync(x => x.PartnerId == partnerId && x.Id == id, ct);
        if (row is not null) await partners.Require("ReadCustomerAddress", (row.ShipToId ?? row.BillToId)!.Value, ct);
        return row;
    }

    public async Task<PartnerItemReference> SaveItem(SavePartnerItemReference request, CancellationToken ct = default)
    {
        await partners.Require("MaintainEdiReferences", request.PartnerId, ct);
        await partners.Require("ReadEdiReferences", request.PartnerId, ct);
        if (request.Id == Guid.Empty || request.ItemId == Guid.Empty) throw new ArgumentException("Mapping and item UUIDs are required.");
        if (request.Qualifier is not ("VP" or "BP" or "UP" or "VN")) throw new ArgumentException("Use VP, BP, UP or VN.");
        Identifier(request.ExternalIdentifier, 48);
        await partners.Require("ReadItem", request.ItemId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await Partner(request.PartnerId, request.IsActive, ct);
        if (!await inventory.Items.AsNoTracking().AnyAsync(x => x.Id == request.ItemId, ct)) throw new ArgumentException("Choose an existing inventory item; no item is automatically created.");
        var row = await db.ItemReferences.SingleOrDefaultAsync(x => x.Id == request.Id, ct);
        if ((row?.Version ?? Guid.Empty) != request.ExpectedVersion) throw new DbUpdateConcurrencyException("Mapping changed. Reload before saving.");
        if (row is null)
        {
            row = new() { Id = request.Id, PartnerId = request.PartnerId, Qualifier = request.Qualifier, ExternalIdentifier = request.ExternalIdentifier };
            db.Add(row);
        }
        else if (row.PartnerId != request.PartnerId || row.Qualifier != request.Qualifier || row.ExternalIdentifier != request.ExternalIdentifier)
            throw new ArgumentException("Mapping identity cannot be reassigned; deactivate and create a new mapping.");
        row.ItemId = request.ItemId; row.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return row;
    }

    public async Task<PartnerLocationReference> SaveLocation(SavePartnerLocationReference request, CancellationToken ct = default)
    {
        await partners.Require("MaintainEdiReferences", request.PartnerId, ct);
        await partners.Require("ReadEdiReferences", request.PartnerId, ct);
        if (request.Id == Guid.Empty || request.AddressId == Guid.Empty) throw new ArgumentException("Mapping and address UUIDs are required.");
        if (request.LocationRole is not ("ST" or "BT")) throw new ArgumentException("Use ST (ship-to) or BT (bill-to).");
        if (string.IsNullOrWhiteSpace(request.Qualifier) || request.Qualifier.Length is < 1 or > 2 || request.Qualifier.Any(c => !char.IsAsciiLetterUpper(c) && !char.IsAsciiDigit(c)))
            throw new ArgumentException("Use the exact one- or two-character X12 location qualifier.");
        Identifier(request.ExternalIdentifier, 80);
        await partners.Require("ReadCustomerAddress", request.AddressId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var partner = await Partner(request.PartnerId, request.IsActive, ct);
        var customerId = partner.CustomerId!.Value;
        await partners.Require("ReadCustomer", customerId, ct);
        var valid = request.LocationRole == "ST"
            ? await customers.ShipTos.AsNoTracking().AnyAsync(x => x.Id == request.AddressId && x.CustomerId == customerId && (!request.IsActive || x.IsActive), ct)
            : await customers.BillTos.AsNoTracking().AnyAsync(x => x.Id == request.AddressId && x.CustomerId == customerId && (!request.IsActive || x.IsActive), ct);
        if (!valid) throw new ArgumentException("Choose an existing address of this role belonging to the linked customer; active mappings require active addresses.");
        var row = await db.LocationReferences.SingleOrDefaultAsync(x => x.Id == request.Id, ct);
        if ((row?.Version ?? Guid.Empty) != request.ExpectedVersion) throw new DbUpdateConcurrencyException("Mapping changed. Reload before saving.");
        if (row is null)
        {
            row = new() { Id = request.Id, PartnerId = partner.Id, CustomerId = customerId, LocationRole = request.LocationRole,
                Qualifier = request.Qualifier, ExternalIdentifier = request.ExternalIdentifier };
            db.Add(row);
        }
        else if (row.PartnerId != request.PartnerId || row.LocationRole != request.LocationRole || row.Qualifier != request.Qualifier || row.ExternalIdentifier != request.ExternalIdentifier)
            throw new ArgumentException("Mapping identity cannot be reassigned; deactivate and create a new mapping.");
        row.ShipToId = request.LocationRole == "ST" ? request.AddressId : null;
        row.BillToId = request.LocationRole == "BT" ? request.AddressId : null; row.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return row;
    }

    private async Task<PartnerEnrollment> Partner(Guid id, bool requireActive, CancellationToken ct)
    {
        await partners.Require("ReadEdiPartner", id, ct);
        var row = await db.Partners.FromSqlInterpolated($"SELECT * FROM edi.partners WHERE id = {id} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Trading partner not found.");
        if (row.CustomerId is null || requireActive && !row.IsActive) throw new ArgumentException("Use a customer-linked partner; active mappings require an active partner.");
        return row;
    }
    private static void Identifier(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(c => c is < ' ' or > '~'))
            throw new ArgumentException($"Use the exact printable-ASCII external identifier (spaces are preserved), up to {max} characters.");
    }
}
