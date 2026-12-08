using System.Net;
using System.Net.Http.Json;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.Sales;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Customer_role_switch_returns_to_same_detail_and_changes_Sales_orders_to_Accounting_terms()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Role-specific customer"));
        var customerId = Guid.Parse(editor.Split('/').Last());
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connectionString));
        var order = new SalesOrder(customerId, new DateOnly(2026, 12, 2));
        db.Add(order); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var salesId = Guid.NewGuid(); var accountingId = Guid.NewGuid();
        await SaveLayout(salesId, LayoutRequest("Customer Sales", LayoutPlacement("sales.customer-details"), LayoutPlacement("sales.customer-open-orders", 100)) with { IsDefault = false });
        await SaveLayout(accountingId, LayoutRequest("Customer Accounting", LayoutPlacement("sales.customer-details"), LayoutPlacement("receivables.customer-terms", 100)) with { IsDefault = false });
        await BindRole(salesId, role: "sales"); await BindRole(accountingId);
        await using var host = RoleTraceHost(); using var browser = RoleBrowser(host);
        var sales = await RoleTrace(browser, editor);
        Assert.That(sales.Html, Does.Contain("data-section-key=\"open-orders\"").And.Contain(order.Number).And.Contain($"/sales/orders/{order.Id}").And.Not.Contain("AR terms and credit"));
        Assert.That(sales.Trace.Sql!.CommandCount, Is.EqualTo(5));
        var target = editor + "/detail?debug&grid&filter=a&filter=b#orders";
        await LayoutToken(browser);
        using (var changed = await browser.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["workspaceRole"] = "accounting", ["returnUrl"] = target })))
        {
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(changed.Headers.Location!.OriginalString, Is.EqualTo(target));
        }
        var accounting = await RoleTrace(browser, editor);
        Assert.That(accounting.Trace.WorkspaceRole, Is.EqualTo("accounting"));
        Assert.That(accounting.Html, Does.Contain("AR terms and credit").And.Not.Contain("data-section-key=\"open-orders\""));
        Assert.That(accounting.Html, Does.Contain("name=\"returnUrl\"").And.Contain("Apply role"));
        // Same prepared widget definition can appear twice, but the owner inquiry executes once.
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var layout = await store.Get(salesId, default);
        var duplicate = LayoutPlacement("sales.customer-open-orders", 101);
        await SaveLayout(salesId, LayoutRequest("Customer Sales", layout.Placements.Concat([duplicate]).ToArray()) with { ExpectedVersion = layout.Version, IsDefault = false });
        await SelectWorkRole(browser, "sales");
        var repeated = await RoleTrace(browser, editor);
        Assert.That(repeated.Trace.DataReads!.Hits, Is.EqualTo(1));
        Assert.That(repeated.Trace.DataReads.Misses, Is.EqualTo(2));
        Assert.That(repeated.Trace.Sql!.CommandCount, Is.EqualTo(5));
    }

    [Test]
    public async Task Customer_open_orders_inquiry_is_bounded_customer_scoped_no_tracking_and_excludes_terminal_orders()
    {
        var customer = Guid.Parse(CustomerTabPath(await Master("customers", null, "Inquiry owner")).Split('/').Last());
        var other = Guid.Parse(CustomerTabPath(await Master("customers", null, "Other owner")).Split('/').Last());
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connectionString));
        var open = Enumerable.Range(1, 22).Select(i => new SalesOrder(customer, new DateOnly(2026, 11, i))).ToArray();
        var cancelled = new SalesOrder(customer, new DateOnly(2026, 12, 3)); cancelled.Cancel();
        var closed = new SalesOrder(customer, new DateOnly(2026, 12, 4));
        var foreign = new SalesOrder(other, new DateOnly(2026, 12, 5));
        db.AddRange(open); db.AddRange(cancelled, closed, foreign); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await LayoutSql("UPDATE sales.sales_orders SET status=4 WHERE id=@id", closed.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<CustomerOpenOrdersInquiry>().Get(customer);
        Assert.That(result.Orders, Has.Count.EqualTo(20)); Assert.That(result.HasMore, Is.True);
        Assert.That(result.Orders.Select(o => o.Id), Is.EqualTo(open.Reverse().Take(20).Select(o => o.Id)));
        Assert.That(scope.ServiceProvider.GetRequiredService<SalesDbContext>().ChangeTracker.Entries(), Is.Empty);
        Assert.That((await scope.ServiceProvider.GetRequiredService<CustomerOpenOrdersInquiry>().Get(Guid.NewGuid())).Orders, Is.Empty);
    }

    private sealed class DenyCustomerOrders : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ReadCustomerSalesOrders");
    }
    [Test]
    public async Task Customer_open_orders_denial_omits_widget_and_owner_inquiry_independently_denies_access()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Denied orders"));
        var id = Guid.NewGuid();
        await SaveLayout(id, LayoutRequest("Sales only", LayoutPlacement("sales.customer-open-orders")) with { IsDefault = false });
        await BindRole(id, role: "sales");
        await using var host = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyCustomerOrders>(); });
        using var browser = RoleBrowser(host);
        var result = await RoleTrace(browser, editor);
        Assert.That(result.Trace.Decisions.Single().Code, Is.EqualTo("PermissionDenied"));
        Assert.That(result.Trace.DataReads!.Misses, Is.EqualTo(1));
        Assert.That(result.Html, Does.Not.Contain("data-section-key=\"open-orders\""));
        await using var scope = host.Services.CreateAsyncScope();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await scope.ServiceProvider.GetRequiredService<CustomerOpenOrdersInquiry>().Get(Guid.Parse(editor.Split('/').Last())));
    }

    [TestCase("https://evil.example/customer")]
    [TestCase("//evil.example/customer")]
    [TestCase("/\\evil.example/customer")]
    public async Task Workspace_role_return_target_rejects_external_redirects(string target)
    {
        await LayoutToken(client);
        using var response = await client.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["workspaceRole"] = "accounting", ["returnUrl"] = target }));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo("/open-work?role=accounting"));
    }

    [Test]
    public async Task Workspace_role_return_target_updates_Open_Work_role_query_and_preserves_other_values_and_fragment()
    {
        await LayoutToken(client);
        using var response = await client.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["workspaceRole"] = "accounting", ["returnUrl"] = "/open-work?role=sales&filter=a&filter=b#work" }));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo("/open-work?role=accounting&filter=a&filter=b#work"));
    }
}
