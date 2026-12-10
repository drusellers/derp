using DERP.Web.Widgets.Customers;
using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Customers;
using DERP.Web.Models.Customers;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.UserInterfaceManagement;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CustomerContextArguments(Guid CustomerId);

public sealed class CustomerContextAdapter(CustomersDbContext db, RequestDataLoader reads) : IScreenContextAdapter
{
    public string Key => "customer";
    public Task<CustomerScreenContext> ResolveCustomer(Guid customerId, CancellationToken ct) =>
        reads.GetAsync("ui.customer-context", new CustomerContextArguments(customerId), "ReadCustomer", customerId, async token =>
        {
            using var activity = UiDiagnostics.Start("context.resolve", CustomerScreens.Detail);
            using var query = UiDiagnostics.Start("db.customer.get", CustomerScreens.Detail);
            var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == customerId, token)
                ?? throw new KeyNotFoundException("Customer was not found.");
            return new CustomerScreenContext(customer);
        }, ct);

    public async Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct)
    {
        var input = arguments.Deserialize<CustomerContextArguments>(UiJson.Options) ?? throw new ArgumentException("Customer context is required.");
        return new(await ResolveCustomer(input.CustomerId, ct), input.CustomerId);
    }
}

public interface ISettingsScreenContext;
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SettingsContextArguments;
public sealed class SettingsContextAdapter : IScreenContextAdapter, ISettingsScreenContext
{
    public string Key => "host-settings";
    public Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new ResolvedScreenContext(this, Guid.Empty));
    }
}
