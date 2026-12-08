using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Web.Controllers;
using DERP.Web.Diagnostics;
using DERP.Web.Models.Customers;
using DERP.Migrations;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;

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

    [TestCase(false)]
    [TestCase(true)]
    public async Task Customer_mvc_detail_renders_shared_layout_and_completed_owned_trace(bool processes)
    {
        var editor = CustomerTabPath(await Master("customers", null, "<Customer & secret@example.test>"));
        var path = editor + "/detail";
        await using var debugFactory = factory.WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["Processes:Enabled"] = processes.ToString() }))
            .ConfigureServices(services =>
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
        var expectedSpans = new List<string>
        {
            "HTTP request", "screen.execute", "screen.resolve", "context.resolve", "data.read", "db.customer.get", "screen.compose",
            "widget.discover", "widget.authorize", "widget.load", "widget.discover", "widget.authorize", "widget.load",
            "screen.render", "region.render", "region.render", "region.render", "widget.render", "widget.render", "layout.resolve", "data.read", "db.command", "db.command", "db.command", "db.command",
            "region.render", "widget.discover"
        };
        if (processes) expectedSpans.AddRange(["widget.applicability", "widget.authorize", "widget.load", "widget.render"]);
        Assert.That(trace.Spans.Select(s => s.Name), Is.EquivalentTo(expectedSpans));
        Assert.That(trace.Sql!.CommandCount, Is.EqualTo(4));
        Assert.That(trace.Sql.IncompleteCount, Is.Zero);
        Assert.That(trace.Sql.DurationMs, Is.GreaterThanOrEqualTo(0));
        Assert.That(trace.DataReads!.Misses, Is.EqualTo(2));
        Assert.That(trace.Decisions.Where(d => d.ProcessKey is null).Select(d => d.Code), Is.All.EqualTo("Included"));
        Assert.That(trace.Decisions, Has.Count.EqualTo(3));
        var instruction = trace.Decisions.Single(d => d.ProcessKey == "order-to-cash");
        Assert.That(instruction.Code, Is.EqualTo(processes ? "Included" : "FeatureDisabled"));
        Assert.That(html.Contains("data-widget-key=\"processes.otc.orientation\"", StringComparison.Ordinal), Is.EqualTo(processes));
        Assert.That(html.Contains("data-region-key=\"instructional\"", StringComparison.Ordinal), Is.EqualTo(processes));
        Assert.That(trace.LayoutKey, Is.EqualTo("code.default"));
        var render = trace.Spans.Single(s => s.Name == "screen.render");
        Assert.That(render.ParentSpanId, Is.EqualTo(trace.Spans.Single(s => s.Name == "screen.execute").SpanId));
        var composition = trace.Spans.Single(s => s.Name == "screen.compose");
        Assert.That(trace.Spans.Where(s => s.Name == "widget.load").Select(s => s.ParentSpanId), Is.All.EqualTo(composition.SpanId));
        var region = trace.Spans.Single(s => s.Name == "region.render" && s.Tags["region.key"]?.ToString() == "main");
        var widget = trace.Spans.Single(s => s.Name == "widget.render"
            && s.Tags["widget.key"]?.ToString() == "sales.customer-details");
        var arWidget = trace.Spans.Single(s => s.Name == "widget.render"
            && s.Tags["widget.key"]?.ToString() == "receivables.customer-terms");
        Assert.That(arWidget.ParentSpanId, Is.EqualTo(region.SpanId));
        Assert.That(region.ParentSpanId, Is.EqualTo(render.SpanId));
        Assert.That(widget.ParentSpanId, Is.EqualTo(region.SpanId));
        Assert.That(widget.Tags["widget.key"]?.ToString(), Is.EqualTo("sales.customer-details"));
        Assert.That(widget.Tags["region.key"]?.ToString(), Is.EqualTo("main"));
        Assert.That(html, Does.Contain("data-region-key=\"main\"").And.Contain("data-widget-key=\"sales.customer-details\""));
        Assert.That(global::System.Text.Json.JsonSerializer.Serialize(trace), Does.Not.Contain("secret@example.test"));
        using var stranger = debugFactory.CreateClient();
        Assert.That((await stranger.GetAsync(endpoint)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await browser.GetAsync("/api/_diagnostics/traces/not-valid")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var secondNormal = await browser.GetStringAsync(path);
        Assert.That(secondNormal, Does.Not.Contain("derp-diagnostics")); // Cookie is not activation.
        Assert.That((await browser.GetAsync("/master-data/customers/" + Guid.NewGuid() + "/detail")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Get(editor + "/edit"), Does.Contain("View customer details")); // Original editor remains.
        using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var allowedController = new CustomersController(new CustomerContextAdapter(db, new RequestDataLoader(new DERP.Web.Development.DevWorkflowAuthorizer())));
        var resolved = (ViewResult)await allowedController.Detail(Guid.Parse(editor.Split('/').Last()), default);
        Assert.That(resolved.Model, Is.TypeOf<CustomerScreenContext>());
        Assert.That(db.ChangeTracker.Entries(), Is.Empty); // Context contains a real, detached entity.
    }

    [Test]
    public async Task Customer_detail_authorizes_before_touching_database()
    {
        // An unconfigured DbContext throws on any query; denial must return before that.
        using var db = new CustomersDbContext(new DbContextOptionsBuilder<CustomersDbContext>().Options);
        var controller = new CustomersController(new CustomerContextAdapter(db, new RequestDataLoader(new DenyCustomer())));
        var result = await controller.Detail(Guid.NewGuid(), default);
        Assert.That(result, Is.TypeOf<StatusCodeResult>());
        Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(403));
    }

    private sealed class AllowContextButDenyWidget : IOperationAuthorizer
    {
        private int customerReads;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            // Context and the Overview tab each authorize entry; the widget must authorize independently afterward.
            Task.FromResult(operation != "ReadCustomer" || ++customerReads <= 2);
    }

    [Test]
    public async Task Customer_widget_permission_is_independent_and_denial_never_resolves_its_loader()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Authorized screen"));
        await using var restrictedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddScoped<IOperationAuthorizer, AllowContextButDenyWidget>();
            services.RemoveAll<CustomerDetailsWidget>();
            services.AddScoped<CustomerDetailsWidget>(_ => throw new InvalidOperationException("Denied loader must not be constructed."));
        }));
        using var browser = restrictedFactory.CreateClient();
        var html = await browser.GetStringAsync(editor + "/detail");
        Assert.That(html, Does.Contain("Authorized screen").And.Contain("Edit customer").And.Contain("data-region-key=\"main\""));
        Assert.That(html, Does.Not.Contain("data-widget-key=\"sales.customer-details\"").And.Not.Contain("Primary contact"));
        Assert.That(html, Does.Contain("data-widget-key=\"receivables.customer-terms\""));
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
