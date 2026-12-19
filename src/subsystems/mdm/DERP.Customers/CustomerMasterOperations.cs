using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Customers;

public sealed record CreateCustomer(Guid Id, string Name, string? Number = null, string? ContactName = null,
    string? Email = null, string? Phone = null, bool IsActive = true);
public sealed record UpdateCustomer(Guid Id, Guid? ExpectedVersion = null,
    FieldChange<string?> Number = default, FieldChange<string?> Name = default,
    FieldChange<string?> ContactName = default, FieldChange<string?> Email = default,
    FieldChange<string?> Phone = default, bool? IsActive = null);
public sealed record CustomerListQuery(bool IncludeInactive = false, int Limit = 100, int Offset = 0);
public sealed record CustomerSummary(Guid Id, string Number, string Name, bool IsActive);
public sealed record CustomerSearchQuery(string Text, bool IncludeInactive = false, int Limit = 20, int Offset = 0);

/// <summary>Shared, authorized master maintenance. Documents and financial policy remain with their owners.</summary>
public sealed class CustomerMasterOperations(CustomersDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<CustomerSummary>> List(CustomerListQuery query, CancellationToken ct = default)
    {
        await Require("ReadCustomer", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0) throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        var rows = await db.Customers.AsNoTracking().Where(e => query.IncludeInactive || e.IsActive)
            .OrderBy(e => e.Number).ThenBy(e => e.Id).Skip(query.Offset).Take(query.Limit)
            .Select(e => new CustomerSummary(e.Id, e.Number, e.Name, e.IsActive)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadCustomer", row.Id, ct);
        return rows.AsReadOnly();
    }

    public async Task<IReadOnlyList<CustomerSearchHit>> Search(CustomerSearchQuery query, CancellationToken ct = default)
    {
        await Require("ReadCustomer", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0) throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        var rows = await db.Customers.SearchCustomers(query.Text, query.IncludeInactive).Skip(query.Offset).Take(query.Limit).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadCustomer", row.Id, ct);
        return rows.AsReadOnly();
    }

    public async Task<long?> CountForList(string? search, bool includeInactive, CancellationToken ct = default)
    {
        await Require("ReadCustomer", Guid.Empty, ct);
        // An aggregate can reveal matches beyond the individually authorized page.
        if (!await authorizer.IsAllowed("CountCustomers", Guid.Empty, ct)) return null;
        return string.IsNullOrWhiteSpace(search)
            ? await db.Customers.LongCountAsync(e => includeInactive || e.IsActive, ct)
            : await db.Customers.SearchCustomers(search, includeInactive).LongCountAsync(ct);
    }

    public async Task<Customer?> Get(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("A customer ID is required.");
        await Require("ReadCustomer", id, ct);
        return await db.Customers.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
    }

    public async Task<Customer> GetByNumber(string number, CancellationToken ct = default)
    {
        await Require("ReadCustomer", Guid.Empty, ct);
        var normalized = Customer.NormalizeNumber(number);
        var row = await db.Customers.AsNoTracking().SingleOrDefaultAsync(e => e.Number == normalized, ct)
            ?? throw new KeyNotFoundException($"Customer '{normalized}' was not found.");
        await Require("ReadCustomer", row.Id, ct);
        return row;
    }

    public async Task<Customer> Create(CreateCustomer request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A stable new-record UUID is required.");
        await Require("MaintainCustomer", request.Id, ct);
        var row = new Customer(request.Name) { Id = request.Id };
        if (request.Number is not null) row.ChangeNumber(request.Number);
        row.UpdateContact(request.ContactName, request.Email, request.Phone);
        if (!request.IsActive) row.Deactivate();
        db.Customers.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Customer> Update(UpdateCustomer request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A customer ID is required.");
        await Require("MaintainCustomer", request.Id, ct);
        if (!request.Number.IsSpecified && !request.Name.IsSpecified && !request.ContactName.IsSpecified
            && !request.Email.IsSpecified && !request.Phone.IsSpecified && request.IsActive is null)
            throw new ArgumentException("Supply at least one field to update.");
        var row = await db.Customers.SingleOrDefaultAsync(e => e.Id == request.Id, ct)
            ?? throw new KeyNotFoundException("Customer was not found.");
        if (request.ExpectedVersion is { } version && (version == Guid.Empty || row.Version != version))
            throw new DbUpdateConcurrencyException("The customer changed. Reload it before retrying.");
        // Validate on a detached candidate first, so a rejected patch never leaves partial tracked changes.
        var candidate = new Customer(request.Name.IsSpecified ? request.Name.Value! : row.Name);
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
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Customer access denied.");
    }
}
