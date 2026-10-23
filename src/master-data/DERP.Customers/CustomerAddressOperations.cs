using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Customers;

public sealed record SaveCustomerAddress(Guid Id, string Code, CustomerAddressData Address, bool IsActive = true, Guid? Version = null);
public sealed record CustomerAddresses(IReadOnlyList<CustomerShipTo> ShipTos, IReadOnlyList<CustomerBillTo> BillTos);

/// <summary>Audited, version-checked setup, not a document posting operation. Deactivate rather than delete.</summary>
public sealed class CustomerAddressOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public async Task<CustomerAddresses> List(Guid customerId, CancellationToken ct = default)
    {
        await Require("ReadCustomerAddresses", customerId, ct);
        await using var db = Context();
        return new(await db.ShipTos.AsNoTracking().Where(a => a.CustomerId == customerId).OrderBy(a => a.Code).Take(1000).ToListAsync(ct),
            await db.BillTos.AsNoTracking().Where(a => a.CustomerId == customerId).OrderBy(a => a.Code).Take(1000).ToListAsync(ct));
    }
    public async Task<object> Save(Guid customerId, bool shipTo, SaveCustomerAddress request, CancellationToken ct = default)
    {
        await Require("ManageCustomerAddresses", customerId, ct);
        if (request.Id == Guid.Empty || request.Address is null) throw new ArgumentException("Address identity and postal information are required.");
        var address = request.Address.Normalize();
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid actor is required.");
        await using var db = Context();
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, ct)) throw new ArgumentException("An active customer is required.");
        if (shipTo)
        {
            var row = await db.ShipTos.SingleOrDefaultAsync(a => a.Id == request.Id, ct);
            if (row is null) { if (request.Version is not null) throw new DbUpdateConcurrencyException("Address was not found."); row = new(request.Id, customerId, request.Code, address); db.Add(row); }
            else Check(row.CustomerId, row.Version);
            row.Update(request.Code, address, request.IsActive); await db.SaveChangesAsync(ct); return row;
        }
        else
        {
            var row = await db.BillTos.SingleOrDefaultAsync(a => a.Id == request.Id, ct);
            if (row is null) { if (request.Version is not null) throw new DbUpdateConcurrencyException("Address was not found."); row = new(request.Id, customerId, request.Code, address); db.Add(row); }
            else Check(row.CustomerId, row.Version);
            row.Update(request.Code, address, request.IsActive); await db.SaveChangesAsync(ct); return row;
        }
        void Check(Guid owner, Guid version)
        { if (owner != customerId) throw new ArgumentException("Address belongs to another customer."); if (request.Version != version) throw new DbUpdateConcurrencyException("Address changed; reload before saving."); }
    }
    /// <summary>Create both address roles atomically; neither is saved if either is invalid.</summary>
    public async Task CreatePair(Guid customerId, SaveCustomerAddress billTo, SaveCustomerAddress shipTo, CancellationToken ct = default)
    {
        await Require("ManageCustomerAddresses", customerId, ct);
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid actor is required.");
        await using var db = Context();
        if (!await db.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, ct)) throw new ArgumentException("An active customer is required.");
        var bill = new CustomerBillTo(billTo.Id, customerId, billTo.Code, billTo.Address);
        var ship = new CustomerShipTo(shipTo.Id, customerId, shipTo.Code, shipTo.Address);
        bill.Update(billTo.Code, billTo.Address, billTo.IsActive);
        ship.Update(shipTo.Code, shipTo.Address, shipTo.IsActive);
        db.AddRange(bill, ship);
        await db.SaveChangesAsync(ct);
    }

    private CustomersDbContext Context() => new(new DbContextOptionsBuilder<CustomersDbContext>().UseNpgsql(source,
        pg => pg.UseParadeDb()).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
    private async Task Require(string verb, Guid id, CancellationToken ct)
    { if (id == Guid.Empty) throw new ArgumentException("A customer is required."); if (!await authorizer.IsAllowed(verb, id, ct)) throw new UnauthorizedAccessException("Customer address access denied."); }
}
