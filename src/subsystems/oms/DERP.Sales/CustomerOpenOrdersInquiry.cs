using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Sales;

public sealed record CustomerOpenOrder(Guid Id, string Number, DateOnly Date, OrderStatus Status);
public sealed record CustomerOpenOrdersSummary(IReadOnlyList<CustomerOpenOrder> Orders, bool HasMore);

/// <summary>Minimal customer-scoped order inquiry; open means not Closed/Cancelled, not outstanding fulfillment or AR.</summary>
public sealed class CustomerOpenOrdersInquiry(SalesDbContext db, IOperationAuthorizer authorizer)
{
    public const int Limit = 20;
    public async Task<CustomerOpenOrdersSummary> Get(Guid customerId, CancellationToken ct = default)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("A customer is required.", nameof(customerId));
        ct.ThrowIfCancellationRequested();
        if (!await authorizer.IsAllowed("ReadCustomerSalesOrders", customerId, ct))
            throw new UnauthorizedAccessException("Customer sales order inquiry access denied.");
        var rows = await db.SalesOrders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.Status != OrderStatus.Closed && o.Status != OrderStatus.Cancelled)
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
            .Select(o => new CustomerOpenOrder(o.Id, o.Number, o.OrderDate, o.Status))
            .Take(Limit + 1).ToListAsync(ct);
        return new(Array.AsReadOnly(rows.Take(Limit).ToArray()), rows.Count > Limit);
    }
}
