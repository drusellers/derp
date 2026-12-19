using DERP.Abstractions;
using DERP.Vendors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Master_list_pagination_links_keep_the_filter_and_show_the_actual_range()
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VendorsDbContext>();
            for (var i = 1; i <= 352; i++)
            {
                var vendor = new Vendor(i <= 351 ? $"Pager match {i}" : "Outside filter");
                vendor.ChangeNumber($"PAGER-{i:D4}");
                db.Vendors.Add(vendor);
            }
            await db.SaveChangesAsync();
        }

        const string path = "/master-data/vendors?Search=Pager%20match";
        var first = await Get(path);
        Assert.That(first, Does.Contain("Showing 1 to 50 of 351 results").And.Contain("aria-current=\"page\"")
            .And.Match("<button[^>]*disabled[^>]*aria-label=\"Previous page\"")
            .And.Contain("…").And.Not.Contain("Outside filter"));
        Assert.That(first, Does.Contain("Search=Pager%20match&amp;PageNumber=8").And.Contain("aria-label=\"Page 8\""));
        var last = await Get(path + "&PageNumber=8");
        Assert.That(last, Does.Contain("Showing 351 to 351 of 351 results").And.Contain("Pager match 351")
            .And.Match("<button[^>]*disabled[^>]*aria-label=\"Next page\""));
        var outside = await Get(path + "&PageNumber=9");
        Assert.That(outside, Does.Contain("No results on page 9").And.Contain("colspan=\"3\">No results</td>")
            .And.Contain("aria-label=\"Previous page\""));

        await using var limitedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOperationAuthorizer>();
            s.AddSingleton<IOperationAuthorizer, VendorCountDenied>();
        }));
        using var limitedClient = limitedHost.CreateClient();
        var limited = await limitedClient.GetStringAsync(path);
        Assert.That(limited, Does.Contain("Showing 1 to 50").And.Contain("aria-label=\"Next page\"")
            .And.Not.Contain("of 351 results").And.Not.Contain("aria-label=\"Page 8\""));
    }

    private sealed class VendorCountDenied : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "CountVendors");
    }
}
