using System.Net;
using DERP.Web.Diagnostics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace DERP.Web.Tests;

public sealed class DiagnosticAccessTests
{
    private sealed class EnvironmentStub : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    internal static DefaultHttpContext Local()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost", 5263);
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        return context;
    }

    [TestCase("Development", true, "localhost", "127.0.0.1", true)]
    [TestCase("Development", true, "[::1]", "::1", true)]
    [TestCase("Development", true, "127.0.0.1", "127.0.0.1", true)]
    [TestCase("Production", true, "localhost", "127.0.0.1", false)]
    [TestCase("Development", false, "localhost", "127.0.0.1", false)]
    [TestCase("Development", true, "evil.example", "127.0.0.1", false)]
    [TestCase("Development", true, "localhost", "192.0.2.1", false)]
    [TestCase("Development", true, "localhost", null, false)]
    public void Access_requires_every_local_gate(string environment, bool enabled, string host, string? ip, bool allowed)
    {
        var access = new DiagnosticAccess(new EnvironmentStub { EnvironmentName = environment },
            Options.Create(new DiagnosticOptions { Enabled = enabled }), new EphemeralDataProtectionProvider(), TimeProvider.System);
        var context = Local();
        context.Request.Host = new HostString(host);
        context.Connection.RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip);
        context.Request.Headers["X-Forwarded-For"] = "127.0.0.1";
        Assert.That(access.Allowed(context), Is.EqualTo(allowed));
    }

    [TestCase("same-origin", "http://localhost:5263", true)]
    [TestCase("none", null, true)]
    [TestCase("same-site", null, false)]
    [TestCase("cross-site", null, false)]
    [TestCase("same-origin", "http://localhost:9999", false)]
    [TestCase("same-origin", "null", false)]
    public void Browser_origin_is_checked(string site, string? origin, bool allowed)
    {
        var access = new DiagnosticAccess(new EnvironmentStub(), Options.Create(new DiagnosticOptions { Enabled = true }),
            new EphemeralDataProtectionProvider(), TimeProvider.System);
        var context = Local();
        context.Request.Headers["Sec-Fetch-Site"] = site;
        if (origin is not null) context.Request.Headers.Origin = origin;
        Assert.That(access.Allowed(context), Is.EqualTo(allowed));
    }

    [Test]
    public void Trace_endpoint_reports_pending_complete_and_foreign_without_granting_access_by_id()
    {
        var access = new DiagnosticAccess(new EnvironmentStub(), Options.Create(new DiagnosticOptions { Enabled = true }),
            new EphemeralDataProtectionProvider(), TimeProvider.System);
        var activation = Local();
        activation.Request.Scheme = "https";
        var owner = access.Session(activation, true)!;
        Assert.That(activation.Response.Headers.SetCookie.ToString().ToLowerInvariant(), Does.Contain("secure"));
        var cookie = activation.Response.Headers.SetCookie.ToString().Split(';')[0];
        var request = Local();
        request.Request.Scheme = "https";
        request.Request.Headers.Cookie = cookie;
        using var store = new TraceStore(Options.Create(new DiagnosticOptions()), TimeProvider.System);
        var traceId = new string('a', 32);
        store.Begin(traceId, "root", owner, "screen");
        var controller = new TraceController(access, store)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = request }
        };
        Assert.That(((Microsoft.AspNetCore.Mvc.ObjectResult)controller.Get(traceId)).StatusCode, Is.EqualTo(202));
        store.Stopped("root", new TraceSpan(traceId, "root", null, "HTTP request", DateTime.UtcNow, 1,
            new Dictionary<string, object?>(), "Unset", []));
        Assert.That(((Microsoft.AspNetCore.Mvc.ObjectResult)controller.Get(traceId)).StatusCode, Is.EqualTo(200));
        var stranger = Local();
        access.Session(stranger, true); // Even another valid local diagnostic session cannot read it.
        stranger.Request.Headers.Cookie = stranger.Response.Headers.SetCookie.ToString().Split(';')[0];
        controller.ControllerContext.HttpContext = stranger;
        Assert.That(controller.Get(traceId), Is.TypeOf<Microsoft.AspNetCore.Mvc.NotFoundResult>());
        Assert.That(controller.Get("invalid"), Is.TypeOf<Microsoft.AspNetCore.Mvc.BadRequestResult>());
    }

    [Test]
    public void Sessions_are_protected_expiring_and_not_implicitly_created_on_retrieval()
    {
        var clock = new TraceStoreTests.Clock();
        var access = new DiagnosticAccess(new EnvironmentStub(), Options.Create(new DiagnosticOptions { Enabled = true }),
            new EphemeralDataProtectionProvider(), clock);
        var context = Local();
        Assert.That(access.Session(context), Is.Null);
        var owner = access.Session(context, true);
        var cookie = context.Response.Headers.SetCookie.ToString().Split(';')[0];
        Assert.That(context.Response.Headers.SetCookie.ToString().ToLowerInvariant(), Does.Contain("httponly").And.Contain("samesite=strict"));
        var subsequent = Local();
        subsequent.Request.Headers.Cookie = cookie;
        Assert.That(access.Session(subsequent), Is.EqualTo(owner));
        clock.Now += TimeSpan.FromMinutes(5);
        Assert.That(access.Session(subsequent), Is.Null);
        subsequent.Request.Headers.Cookie = DiagnosticAccess.CookieName + "=tampered";
        Assert.That(access.Session(subsequent), Is.Null);
    }
}
