using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Web.Controllers;
using DERP.Web.Diagnostics;
using DERP.Web.Models.Customers;
using DERP.Migrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    // TestServer has no network peer. Supply one in this fixture only, never in the application gate.
    private sealed class LoopbackPeer : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, pipeline) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Loopback;
                await pipeline();
            });
            next(app);
        };
    }
    private sealed class DenyCustomer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    [Test]
    public async Task Customer_mvc_detail_renders_shared_layout_and_completed_owned_trace()
    {
        var editor = CustomerTabPath(await Master("customers", null, "<Customer & secret@example.test>"));
        var path = editor + "/detail";
        await using var debugFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            services.AddTransient<IStartupFilter, LoopbackPeer>();
        }));
        using var browser = debugFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost")
        });
        var normal = await browser.GetStringAsync(path);
        Assert.That(normal, Does.Contain("&lt;Customer &amp; secret@example.test&gt;").And.Contain("Edit customer").And.Contain("app-sidebar"));
        Assert.That(normal, Does.Not.Contain("derp-diagnostics"));
        using var initial = await browser.GetAsync(path + "?debug");
        Assert.That(initial.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(initial.Headers.CacheControl?.NoStore, Is.True);
        var html = await initial.Content.ReadAsStringAsync();
        var traceId = Regex.Match(html, "data-trace-id=\"([a-f0-9]{32})\"").Groups[1].Value;
        Assert.That(traceId, Has.Length.EqualTo(32));
        var endpoint = "/api/_diagnostics/traces/" + traceId;
        TraceSnapshot? trace = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            using var response = await browser.GetAsync(endpoint);
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.Accepted));
            trace = await response.Content.ReadFromJsonAsync<TraceSnapshot>();
            if (response.StatusCode == HttpStatusCode.OK) break;
            await Task.Delay(25);
        }
        Assert.That(trace!.Completed, Is.True);
        Assert.That(trace.ScreenKey, Is.EqualTo("sales.customers.detail"));
        Assert.That(trace.Spans.Select(s => s.Name), Is.EquivalentTo(new[]
        {
            "HTTP request", "screen.execute", "screen.resolve", "context.resolve", "db.customer.get", "screen.render"
        }));
        var render = trace.Spans.Single(s => s.Name == "screen.render");
        Assert.That(render.ParentSpanId, Is.EqualTo(trace.Spans.Single(s => s.Name == "screen.execute").SpanId));
        Assert.That(global::System.Text.Json.JsonSerializer.Serialize(trace), Does.Not.Contain("secret@example.test"));
        using var stranger = debugFactory.CreateClient();
        Assert.That((await stranger.GetAsync(endpoint)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await browser.GetAsync("/api/_diagnostics/traces/not-valid")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var secondNormal = await browser.GetStringAsync(path);
        Assert.That(secondNormal, Does.Not.Contain("derp-diagnostics")); // Cookie is not activation.
        Assert.That((await browser.GetAsync("/master-data/customers/" + Guid.NewGuid() + "/detail")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Get(editor), Does.Contain("View customer details")); // Original editor remains.
        using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var allowedController = new CustomersController(db, new DERP.Web.Development.DevWorkflowAuthorizer());
        var resolved = (ViewResult)await allowedController.Detail(Guid.Parse(editor.Split('/').Last()), default);
        Assert.That(resolved.Model, Is.TypeOf<CustomerScreenContext>());
        Assert.That(db.ChangeTracker.Entries(), Is.Empty); // Context contains a real, detached entity.
    }

    [Test]
    public async Task Customer_detail_authorizes_before_touching_database()
    {
        // An unconfigured DbContext throws on any query; denial must return before that.
        using var db = new CustomersDbContext(new DbContextOptionsBuilder<CustomersDbContext>().Options);
        var controller = new CustomersController(db, new DenyCustomer());
        var result = await controller.Detail(Guid.NewGuid(), default);
        Assert.That(result, Is.TypeOf<StatusCodeResult>());
        Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(403));
    }

    [Test]
    public async Task Disabled_diagnostics_do_not_activate_even_on_debug_query()
    {
        var editor = CustomerTabPath(await Master("customers", null, "No debugging"));
        var html = await Get(editor + "/detail?debug");
        Assert.That(html, Does.Not.Contain("derp-diagnostics").And.Not.Contain("diagnostics.js"));
        using var result = await client.GetAsync("/api/_diagnostics/traces/" + new string('a', 32));
        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
