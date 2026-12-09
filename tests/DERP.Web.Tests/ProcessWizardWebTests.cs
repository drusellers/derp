using System.Net;
using System.Net.Http.Json;
using DERP.Web.Diagnostics;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Processes;
using DERP.Purchasing;
using DERP.Sales;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task AssertGuidedStep(string order, string step, StepCompletion completion, StepReadiness? readiness = null)
    {
        var key = order.Split('/', StringSplitOptions.RemoveEmptyEntries)[0];
        var id = order.Split('/').Last();
        var html = await Get($"/processes/{key}/steps/{step}?subjectId={id}");
        var row = Regex.Match(html, $"""<li data-step-key="{step}"[^>]*>""").Value;
        Assert.That(row, Is.Not.Empty);
        Assert.That(row, Does.Contain($"data-completion=\"{completion}\""));
        if (readiness is not null) Assert.That(row, Does.Contain($"data-readiness=\"{readiness}\""));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Guided_walkthrough_attaches_real_orders_from_standard_screens_and_reuses_authorized_context(bool purchasing)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var partner = "WIZ-" + suffix;
        await Master(purchasing ? "vendors" : "customers", partner, "Wizard partner");
        await Master("items", "WIZ-I-" + suffix, "Wizard item");
        if (purchasing) await Supplier(partner, "WIZ-I-" + suffix, "10");
        var root = purchasing ? "/procure-to-pay" : "/order-to-cash";
        var key = purchasing ? "procure-to-pay" : "order-to-cash";
        var order = await Create(root + "/orders/new", new() { ["Input.PartnerNumber"] = partner, ["Input.Date"] = "2026-01-15" });
        var id = Guid.Parse(order.Split('/').Last());
        Assert.That(await Get(order), Does.Contain("Continue guided walkthrough").And.Contain("/processes/" + key));
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        string number; Guid version;
        if (purchasing)
        {
            var db = services.GetRequiredService<PurchasingDbContext>();
            var saved = await db.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id);
            number = saved.Number; version = saved.Version;
            var evaluator = services.GetRequiredService<ProcessEvaluator<PurchasingProcessContext>>();
            var subject = new ProcessSubject("purchase.order", id);
            var first = await evaluator.Context(subject, default);
            await evaluator.Evaluate(subject, default);
            Assert.That(await evaluator.Context(subject, default), Is.SameAs(first));
        }
        else
        {
            var db = services.GetRequiredService<SalesDbContext>();
            var saved = await db.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id);
            number = saved.Number; version = saved.Version;
            var evaluator = services.GetRequiredService<ProcessEvaluator<SalesProcessContext>>();
            var subject = new ProcessSubject("sales.order", id);
            var first = await evaluator.Context(subject, default);
            await evaluator.Evaluate(subject, default);
            Assert.That(await evaluator.Context(subject, default), Is.SameAs(first));
        }
        var path = $"/processes/{key}/steps/entry?subjectId={id}";
        var html = await Get(path);
        await using (var tracedHost = RoleTraceHost())
        using (var browser = RoleBrowser(tracedHost))
        {
            var traced = await browser.GetStringAsync(path + "&debug");
            var traceId = Regex.Match(traced, "data-trace-id=\"([a-f0-9]{32})\"").Groups[1].Value;
            Assert.That(traceId, Has.Length.EqualTo(32));
            TraceSnapshot? trace = null;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                using var response = await browser.GetAsync("/api/_diagnostics/traces/" + traceId);
                trace = await response.Content.ReadFromJsonAsync<TraceSnapshot>();
                if (response.StatusCode == HttpStatusCode.OK) break;
                await Task.Delay(25);
            }
            Assert.That(trace!.Completed, Is.True);
            Assert.That(trace.Spans.Count(s => s.Name == "context.resolve"), Is.EqualTo(1), "All steps must reuse one request context.");
            Assert.That(trace.Sql!.CommandCount, Is.GreaterThan(0));
            Assert.That(System.Text.Json.JsonSerializer.Serialize(trace), Does.Not.Contain("Wizard partner").And.Not.Contain(id.ToString()));
        }
        Assert.That(html, Does.Contain("Wizard partner").And.Contain(number).And.Contain("data-completion=\"NotStarted\""));
        Assert.That(await Get($"/processes/{key}/steps/approval?OrderNumber={number}"), Does.Contain("Wizard partner"));
        var beforeExplicitWrite = purchasing
            ? await services.GetRequiredService<PurchasingDbContext>().PurchaseOrders.AsNoTracking().Where(o => o.Id == id).Select(o => o.Version).SingleAsync()
            : await services.GetRequiredService<SalesDbContext>().SalesOrders.AsNoTracking().Where(o => o.Id == id).Select(o => o.Version).SingleAsync();
        Assert.That(beforeExplicitWrite, Is.EqualTo(version), "Context resolution and lesson navigation must not write the order.");
        await OrderAction(order, "AddLine", new() { ["Input.ItemNumber"] = "WIZ-I-" + suffix, ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        var updated = await Get(path);
        Assert.That(updated, Does.Contain("0 / 1 fully processed lines"));
        await AssertGuidedStep(order, "entry", purchasing ? StepCompletion.Completed : StepCompletion.Partial);
        var conventional = purchasing ? "/purchasing/orders/" : "/sales/orders/";
        Assert.That(await Get(conventional + id), Does.Contain("Continue guided walkthrough"));
        using var missing = await client.GetAsync($"/processes/{key}?subjectId={Guid.NewGuid()}");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var duplicate = await client.GetAsync($"/processes/{key}?subjectId={id}&subjectId={Guid.NewGuid()}");
        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        if (purchasing)
        {
            var db = services.GetRequiredService<PurchasingDbContext>();
            Assert.That((await db.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Version, Is.Not.EqualTo(version), "Only the explicit AddLine operation changes the order.");
        }
        else
        {
            var db = services.GetRequiredService<SalesDbContext>();
            Assert.That((await db.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).Version, Is.Not.EqualTo(version));
        }
    }
}

public sealed class GuidedContextAuthorizationTests
{
    private sealed class Authorizer(bool allowed) : IOperationAuthorizer
    {
        public int Calls;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult(allowed); }
    }
    [TestCase(false)]
    [TestCase(true)]
    public void Denied_subjects_are_rejected_before_any_business_query(bool purchasing)
    {
        var authorizer = new Authorizer(false);
        if (purchasing)
        {
            using var orders = new PurchasingDbContext(new DbContextOptionsBuilder<PurchasingDbContext>().Options);
            using var vendors = new VendorsDbContext(new DbContextOptionsBuilder<VendorsDbContext>().Options);
            var process = new PurchasingGuidedProcess(orders, vendors, null!, authorizer, new(true));
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await process.ResolveContext(new("purchase.order", Guid.NewGuid()), default));
        }
        else
        {
            using var orders = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().Options);
            using var customers = new CustomersDbContext(new DbContextOptionsBuilder<CustomersDbContext>().Options);
            var process = new SalesGuidedProcess(orders, customers, null!, authorizer, new(true));
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await process.ResolveContext(new("sales.order", Guid.NewGuid()), default));
        }
        Assert.That(authorizer.Calls, Is.EqualTo(1));
    }
}
