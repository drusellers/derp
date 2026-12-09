using DERP.Web.Widgets.Customers;
using System.Diagnostics;
using System.Net;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace DERP.Web.Tests;

public sealed class CompositionGridTests
{
    private sealed class EnvironmentStub(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private sealed class ActivityFeature(Activity activity) : IHttpActivityFeature
    {
        public Activity Activity { get; set; } = activity;
    }

    [TestCase("?grid", "GET", "Development", true, "127.0.0.1", true, true, false)]
    [TestCase("?grid&debug", "GET", "Development", true, "127.0.0.1", true, true, true)]
    [TestCase("?debug", "GET", "Development", true, "127.0.0.1", true, false, true)]
    [TestCase("", "GET", "Development", true, "127.0.0.1", true, false, false)]
    [TestCase("?grid", "POST", "Development", true, "127.0.0.1", true, false, false)]
    [TestCase("?grid", "GET", "Production", true, "127.0.0.1", true, false, false)]
    [TestCase("?grid", "GET", "Development", false, "127.0.0.1", true, false, false)]
    [TestCase("?grid", "GET", "Development", true, null, true, false, false)]
    [TestCase("?grid", "GET", "Development", true, "192.0.2.10", true, false, false)]
    [TestCase("?grid", "GET", "Development", true, "127.0.0.1", false, false, false)]
    public async Task Grid_is_request_opt_in_and_uses_the_existing_local_gate_without_implying_trace_collection(
        string query, string method, string environment, bool enabled, string? peer, bool screenMetadata, bool grid, bool debug)
    {
        var options = Options.Create(new DiagnosticOptions { Enabled = enabled });
        using var store = new TraceStore(options, TimeProvider.System);
        using var collector = new TraceCollector(store);
        var access = new DiagnosticAccess(new EnvironmentStub(environment), options, new EphemeralDataProtectionProvider(), TimeProvider.System);
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Scheme = "http";
        http.Request.Host = new HostString("localhost", 5263);
        http.Request.QueryString = new QueryString(query);
        http.Connection.RemoteIpAddress = peer is null ? null : IPAddress.Parse(peer);
        if (screenMetadata) http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            new EndpointMetadataCollection(new ScreenAttribute(CustomerScreens.Detail)), "Customer detail"));
        using var activity = new Activity("request").Start();
        http.Features.Set<IHttpActivityFeature>(new ActivityFeature(activity));
        var invoked = false;
        await new ScreenExecutionMiddleware(_ => { invoked = true; return Task.CompletedTask; }).InvokeAsync(http, access, collector);
        Assert.That(invoked, Is.True);
        Assert.That(http.Features.Get<CompositionGrid>() is not null, Is.EqualTo(grid));
        Assert.That(http.Features.Get<DiagnosticCapture>() is not null, Is.EqualTo(debug));
        if (grid || debug) Assert.That(http.Response.Headers.CacheControl.ToString(), Is.EqualTo("no-store"));
    }
}
