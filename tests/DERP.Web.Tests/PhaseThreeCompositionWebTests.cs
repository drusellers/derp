using DERP.Web.Widgets.Customers;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class ArMustNotBeAuthorized : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            operation == "ReadCustomerFinancialSettings"
                ? throw new InvalidOperationException("Disabled feature must not authorize or load AR.")
                : Task.FromResult(true);
    }

    private async Task<(TraceSnapshot[] Traces, string Html)> CapturePhaseThree(Action<IServiceCollection> configure, int requests = 1)
    {
        var editor = CustomerTabPath(await Master("customers", null, "Private customer fixture"));
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            services.AddTransient<IStartupFilter, LoopbackPeer>();
            configure(services);
        }));
        using var browser = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        var traces = new List<TraceSnapshot>();
        var html = "";
        for (var request = 0; request < requests; request++)
        {
            html = await browser.GetStringAsync(editor + "/detail?debug&grid");
            var traceId = Regex.Match(html, "data-trace-id=\"([a-f0-9]{32})\"").Groups[1].Value;
            Assert.That(traceId, Has.Length.EqualTo(32));
            TraceSnapshot? trace = null;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                using var response = await browser.GetAsync("/api/_diagnostics/traces/" + traceId);
                Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.Accepted));
                trace = await response.Content.ReadFromJsonAsync<TraceSnapshot>();
                if (response.StatusCode == HttpStatusCode.OK) break;
                await Task.Delay(25);
            }
            Assert.That(trace!.Completed, Is.True);
            Assert.That(global::System.Text.Json.JsonSerializer.Serialize(trace), Does.Not.Contain("Private customer fixture").And.Not.Contain("SELECT"));
            traces.Add(trace);
        }
        return (traces.ToArray(), html);
    }

    [Test]
    public async Task Duplicate_AR_placements_share_one_authorized_query_but_not_across_requests()
    {
        var result = await CapturePhaseThree(services => services.AddSingleton(
            new DefaultWidgetPlacement(CustomerScreens.Detail, "main", "receivables.customer-terms", 101)), requests: 2);
        foreach (var trace in result.Traces)
        {
            Assert.That(trace.Sql!.CommandCount, Is.EqualTo(4), "Customer, layout-selection probe, AR read and one shared navigation read, despite two AR occurrences.");
            Assert.That(trace.Sql.PotentialDuplicates, Is.Zero);
            Assert.That(trace.DataReads!.Hits, Is.EqualTo(1));
            Assert.That(trace.DataReads.Misses, Is.EqualTo(2));
            Assert.That(trace.Decisions, Has.Count.EqualTo(4));
            Assert.That(trace.Decisions.Select(d => d.Code), Is.All.EqualTo("Included"));
            Assert.That(trace.Decisions.Select(d => d.PlacementIndex), Is.EquivalentTo(new[] { 1, 2, 3, 4 }));
        }
        Assert.That(result.Traces[0].TraceId, Is.Not.EqualTo(result.Traces[1].TraceId));
    }

    [Test]
    public async Task Disabled_AR_capability_is_explained_and_never_authorized_or_queried()
    {
        var result = await CapturePhaseThree(services =>
        {
            services.RemoveAll<UiFeature>();
            services.AddSingleton(new UiFeature("customers"));
            services.AddSingleton(new UiFeature("receivables", false));
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer, ArMustNotBeAuthorized>();
        });
        var trace = result.Traces.Single();
        Assert.That(trace.Sql!.CommandCount, Is.EqualTo(3));
        Assert.That(trace.DataReads!.Misses, Is.EqualTo(1));
        Assert.That(trace.Decisions.Single(d => d.WidgetKey == "receivables.customer-terms").Code, Is.EqualTo("FeatureDisabled"));
        Assert.That(result.Html, Does.Not.Contain("AR terms and credit").And.Not.Contain("data-widget-key=\"receivables.customer-terms\""));
    }

    [Test]
    public async Task SQL_and_cache_totals_survive_even_a_one_span_trace_budget()
    {
        var result = await CapturePhaseThree(services =>
            services.PostConfigure<DiagnosticOptions>(o => o.MaximumSpans = 1));
        var trace = result.Traces.Single();
        Assert.That(trace.Truncated, Is.True);
        Assert.That(trace.Spans, Has.Count.EqualTo(1));
        Assert.That(trace.Sql!.CommandCount, Is.EqualTo(4));
        Assert.That(trace.DataReads!.Misses, Is.EqualTo(2));
        Assert.That(trace.DecisionsTruncated, Is.True);
    }

    [Test]
    public async Task Denied_AR_permission_is_explained_with_no_AR_query_or_cache_access()
    {
        var result = await CapturePhaseThree(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer, DenyArTerms>();
        });
        var trace = result.Traces.Single();
        Assert.That(trace.Sql!.CommandCount, Is.EqualTo(3));
        Assert.That(trace.DataReads!.Hits, Is.Zero);
        Assert.That(trace.DataReads.Misses, Is.EqualTo(1));
        Assert.That(trace.Decisions.Single(d => d.WidgetKey == "receivables.customer-terms").Code, Is.EqualTo("PermissionDenied"));
    }
}
