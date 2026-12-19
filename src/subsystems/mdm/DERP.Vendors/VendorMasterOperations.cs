using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Vendors;

public sealed record CreateVendor(Guid Id, string Name, string? Number = null, string? ContactName = null,
    string? Email = null, string? Phone = null, bool IsActive = true);
public sealed record UpdateVendor(Guid Id, Guid? ExpectedVersion = null,
    FieldChange<string?> Number = default, FieldChange<string?> Name = default,
    FieldChange<string?> ContactName = default, FieldChange<string?> Email = default,
    FieldChange<string?> Phone = default, bool? IsActive = null);
public sealed record VendorListQuery(bool IncludeInactive = false, int Limit = 100, int Offset = 0, string? Search = null);
public sealed record VendorSummary(Guid Id, string Number, string Name, bool IsActive);

/// <summary>Shared, authorized master maintenance. Documents and financial policy remain with their owners.</summary>
public sealed class VendorMasterOperations(VendorsDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<VendorSummary>> List(VendorListQuery query, CancellationToken ct = default)
    {
        await Require("ReadVendor", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0) throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        var rows = await MatchingVendors(query.Search, query.IncludeInactive).OrderBy(e => e.Number).ThenBy(e => e.Id).Skip(query.Offset).Take(query.Limit)
            .Select(e => new VendorSummary(e.Id, e.Number, e.Name, e.IsActive)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadVendor", row.Id, ct);
        return rows.AsReadOnly();
    }

    public async Task<long?> CountForList(string? search, bool includeInactive, CancellationToken ct = default)
    {
        await Require("ReadVendor", Guid.Empty, ct);
        // An aggregate can reveal matches beyond the individually authorized page.
        return await authorizer.IsAllowed("CountVendors", Guid.Empty, ct) ? await MatchingVendors(search, includeInactive).LongCountAsync(ct) : null;
    }

    private IQueryable<Vendor> MatchingVendors(string? search, bool includeInactive)
    {
        if (search?.Length > 200) throw new ArgumentException("Search is limited to 200 characters.");
        var term = search?.Trim();
        return db.Vendors.AsNoTracking().Where(e => includeInactive || e.IsActive)
            .Where(e => term == null || term == "" || e.Number.Contains(term) || e.Name.Contains(term));
    }

    public async Task<Vendor?> Get(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("A vendor ID is required.");
        await Require("ReadVendor", id, ct);
        return await db.Vendors.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
    }

    public async Task<Vendor> GetByNumber(string number, CancellationToken ct = default)
    {
        await Require("ReadVendor", Guid.Empty, ct);
        var normalized = Vendor.NormalizeNumber(number);
        var row = await db.Vendors.AsNoTracking().SingleOrDefaultAsync(e => e.Number == normalized, ct)
            ?? throw new KeyNotFoundException($"Vendor '{normalized}' was not found.");
        await Require("ReadVendor", row.Id, ct);
        return row;
    }

    public async Task<Vendor> Create(CreateVendor request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A stable new-record UUID is required.");
        await Require("MaintainVendor", request.Id, ct);
        var row = new Vendor(request.Name) { Id = request.Id };
        if (request.Number is not null) row.ChangeNumber(request.Number);
        row.UpdateContact(request.ContactName, request.Email, request.Phone);
        if (!request.IsActive) row.Deactivate();
        db.Vendors.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Vendor> Update(UpdateVendor request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A vendor ID is required.");
        await Require("MaintainVendor", request.Id, ct);
        if (!request.Number.IsSpecified && !request.Name.IsSpecified && !request.ContactName.IsSpecified
            && !request.Email.IsSpecified && !request.Phone.IsSpecified && request.IsActive is null)
            throw new ArgumentException("Supply at least one field to update.");
        var row = await db.Vendors.SingleOrDefaultAsync(e => e.Id == request.Id, ct)
            ?? throw new KeyNotFoundException("Vendor was not found.");
        if (request.ExpectedVersion is { } version && (version == Guid.Empty || row.Version != version))
            throw new DbUpdateConcurrencyException("The vendor changed. Reload it before retrying.");
        // Validate on a detached candidate first, so a rejected patch never leaves partial tracked changes.
        var candidate = new Vendor(request.Name.IsSpecified ? request.Name.Value! : row.Name);
        candidate.ChangeNumber(request.Number.IsSpecified ? request.Number.Value! : row.Number);
        candidate.UpdateContact(request.ContactName.IsSpecified ? request.ContactName.Value : row.ContactName,
            request.Email.IsSpecified ? request.Email.Value : row.Email, request.Phone.IsSpecified ? request.Phone.Value : row.Phone);
        row.ChangeNumber(candidate.Number); row.Rename(candidate.Name);
        row.UpdateContact(candidate.ContactName, candidate.Email, candidate.Phone);
        if (request.IsActive is true) row.Activate(); else if (request.IsActive is false) row.Deactivate();
        await db.SaveChangesAsync(ct);
        return row;
    }

    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Vendor access denied.");
    }
}
