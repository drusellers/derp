using System.Net;
using DERP.Abstractions;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task Counterparty_statement_direct_load_uses_inclusive_accounting_dates_and_unapplied_money(bool vendor)
    {
        var cash = await CashDraft(vendor);
        var cashId = Guid.Parse(cash.Split('/').Last());
        Guid id;
        if (vendor)
        {
            await using var db = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
            id = (await db.Payments.SingleAsync(p => p.Id == cashId)).VendorId;
        }
        else
        {
            await using var db = new DERP.Receivables.ReceivablesDbContext(ModuleContexts.Options<DERP.Receivables.ReceivablesDbContext>("receivables", connectionString));
            id = (await db.Receipts.SingleAsync(p => p.Id == cashId)).CustomerId;
        }
        using (var post = await Post(cash, new() { ["CommandId"] = Guid.NewGuid().ToString(), ["Date"] = "2026-01-16" }))
            await AssertRedirect(post);
        var area = vendor ? "vendors" : "customers";
        var statement = $"/master-data/{area}/{id}/statement";
        Assert.That(await Get(statement + "?AsOf=2026-01-15"), Does.Contain("Net balance 0.00"));
        var inclusive = await Get(statement + "?AsOf=2026-01-16");
        Assert.That(inclusive, Does.Contain("Net balance -10.00").And.Contain(cash).And.Contain("Unapplied"));
        Assert.That(await Get(statement + "?AsOf=bad"), Does.Not.Contain("Net balance"));
        Assert.That(await Get($"/master-data/{area}/{id}"), Does.Contain(statement));
        using var unknown = await client.GetAsync($"/master-data/{area}/{Guid.NewGuid()}/statement");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess(vendor ? "VendorStatement" : "Statement", id));
        }));
        using var denied = deniedFactory.CreateClient();
        using var response = await denied.GetAsync(statement);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("Cash workflow partner"));
    }

    [TestCase("receivables", "1100", "1000", "-7.00")]
    [TestCase("payables", "1000", "2000", "-7.00")]
    [TestCase("received-not-invoiced", "1000", "2100", "-7.00")]
    public async Task Reconciliation_includes_manual_GL_on_the_inclusive_accounting_date(string kind, string debit, string credit, string difference)
    {
        var journal = await Create("/finance/journals/new", new()
        {
            ["Input.Description"] = "Manual control account difference", ["Input.Date"] = "2026-01-16"
        });
        await Append(journal, debit, "7", "0");
        await Append(journal, credit, "0", "7");
        var html = await Get(journal);
        using (var post = await Post(journal + "?handler=Post", new()
        {
            ["version"] = Hidden(html, "version"), ["commandId"] = Guid.NewGuid().ToString()
        })) await AssertRedirect(post);
        var route = "/finance/reconciliation/" + kind;
        Assert.That(await Get(route + "?AsOf=2026-01-15"), Does.Contain("Difference</dt><dd>0.00"));
        Assert.That(await Get(route + "?AsOf=2026-01-16"), Does.Contain("Subledger</dt><dd>0.00")
            .And.Contain("General ledger</dt><dd>7.00").And.Contain("Difference</dt><dd>" + difference));
    }

    [TestCase("receivables", "Reconcile")]
    [TestCase("payables", "ReconcilePayables")]
    [TestCase("received-not-invoiced", "ReconcileReceiving")]
    public async Task Reconciliation_direct_routes_validate_dates_and_enforce_operation_permissions(string kind, string permission)
    {
        var path = "/finance/reconciliation/" + kind;
        Assert.That(await Get(path + "?AsOf=2026-01-15"), Does.Contain("Difference</dt><dd>0.00").And.Contain("Manual journals"));
        Assert.That(await Get(path + "?AsOf=invalid"), Does.Not.Contain("Difference</dt>"));
        Assert.That(await Get("/finance"), Does.Contain(path));
        using var unknown = await client.GetAsync("/finance/reconciliation/unknown");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess(permission));
        }));
        using var denied = deniedFactory.CreateClient();
        using var response = await denied.GetAsync(path + "?AsOf=invalid");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
