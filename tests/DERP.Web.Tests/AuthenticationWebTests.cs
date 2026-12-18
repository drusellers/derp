using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.IAM;
using DERP.Migrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string LoginPassword = "A long local authentication password";
    private sealed class AuthenticationPeer(IPAddress? address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) => { context.Connection.RemoteIpAddress = address; return continuation(context); });
            next(app);
        };
    }
    private WebApplicationFactory<Program> RealAuthentication(IPAddress? peer, string roles = "ui,api", string? connection = null) =>
        new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connection ?? connectionString,
            ["Runtime:Roles"] = roles,
            ["Test:PersistedWorkspaceNavigation"] = "true"
        }, authenticatedFixture: false).WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IStartupFilter>(new AuthenticationPeer(peer))));

    private static HttpClient AnonymousClient(WebApplicationFactory<Program> app) => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    private static async Task<HttpResponseMessage> AuthenticationPost(HttpClient browser, string path, Dictionary<string, string> values)
    {
        var html = await browser.GetStringAsync(path);
        values["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken");
        foreach (var name in new[] { "Input.NewId", "Input.Id", "Input.CommandId" })
        {
            var value = Hidden(html, name, required: false);
            if (value.Length > 0) values.TryAdd(name, value);
        }
        return await browser.PostAsync(path, new FormUrlEncodedContent(values));
    }
    private static async Task AssertAuthProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var json = JsonDocument.Parse(text);
        Assert.That(json.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(json.RootElement.GetProperty("code").GetString(), Is.EqualTo(code));
    }
    private static async Task InitializeAuthentication(HttpClient browser)
    {
        using var setup = await AuthenticationPost(browser, "/authentication/setup", new() { ["Password"] = LoginPassword, ["Confirmation"] = LoginPassword });
        Assert.That(await AssertRedirect(setup), Is.EqualTo("/authentication/login"));
    }
    private static Task<HttpResponseMessage> SignIn(HttpClient browser, string? password = null) => AuthenticationPost(browser,
        "/authentication/login", new() { ["UserName"] = "sa", ["Password"] = password ?? LoginPassword });

    [Test]
    public async Task Real_authentication_bootstrap_login_audit_logout_replay_and_restart()
    {
        await using var app = RealAuthentication(IPAddress.Loopback);
        using var browser = AnonymousClient(app);
        using (var api = await browser.GetAsync("/api/status")) await AssertAuthProblem(api, HttpStatusCode.ServiceUnavailable, "engine_setup_required");
        using (var page = await browser.GetAsync("/finance")) Assert.That(await AssertRedirect(page), Is.EqualTo("/authentication/setup"));
        using (var noCsrf = await browser.PostAsync("/authentication/setup", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["Password"] = LoginPassword, ["Confirmation"] = LoginPassword }))) Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await InitializeAuthentication(browser);
        using (var api = await browser.GetAsync("/api/status")) await AssertAuthProblem(api, HttpStatusCode.Unauthorized, "login_required");
        using (var bad = await SignIn(browser, "not the password"))
        {
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await bad.Content.ReadAsStringAsync(), Does.Contain("Invalid username or password.").And.Not.Contain("not the password"));
        }
        string copiedCookie;
        using (var login = await SignIn(browser))
        {
            await AssertRedirect(login);
            var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("DERP.Session="));
            Assert.That(cookie.ToLowerInvariant(), Does.Contain("httponly").And.Contain("samesite=lax").And.Not.Contain("expires=").And.Not.Contain("max-age="));
            copiedCookie = cookie.Split(';')[0];
        }
        using (var api = await browser.GetAsync("/api/status")) Assert.That(api.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var write = await AuthenticationPost(browser, "/master-data/customers/new", new()
        { ["Input.Name"] = "Authenticated customer", ["Input.Number"] = "AUTH-C", ["Input.IsActive"] = "true" })) await AssertRedirect(write);
        await using (var db = new DERP.Customers.CustomersDbContext(ModuleContexts.Options<DERP.Customers.CustomersDbContext>("customers", connectionString)))
        await using (var iam = new IamDbContext(ModuleContexts.Options<IamDbContext>("IAM", connectionString)))
            Assert.That((await db.Customers.SingleAsync(c => c.Number == "AUTH-C")).CreatedBy, Is.EqualTo((await iam.Users.SingleAsync()).Id.ToString("D")));
        using (var noCsrf = await browser.PostAsJsonAsync("/api/system/logs", new { source = "DERP", level = "Information" }))
            await AssertAuthProblem(noCsrf, HttpStatusCode.BadRequest, "antiforgery_required");
        var shell = await browser.GetStringAsync("/");
        Assert.That(Regex.Match(shell, """(?s)<div class="workspace-bar">.*?</div>""").Value,
            Does.Contain("""<p class="session-context">Signed in as <strong>sa</strong></p>""").And.Not.Contain("no login"));
        var logoutForms = Regex.Matches(shell, """(?s)<div class="sidebar-bottom">\s*(<form class="sidebar-account"[^>]*>.*?</form>)\s*<div class="sidebar-footer">""");
        Assert.That(logoutForms, Has.Count.EqualTo(2), "Desktop and mobile sidebars both include account controls.");
        Assert.That(Regex.Match(shell, """(?s)<header class="app-header">.*?</header>""").Value, Does.Not.Contain("Sign out"));
        foreach (Match sidebar in logoutForms)
            Assert.That(sidebar.Groups[1].Value, Does.Contain("method=\"post\"").And.Contain("action=\"/authentication/logout\"")
                .And.Contain("<span>sa</span>").And.Contain("aria-label=\"Sign out\" title=\"Sign out\"")
                .And.Contain("m16 17 5-5-5-5").And.Contain("__RequestVerificationToken"));
        var token = Hidden(logoutForms[0].Groups[1].Value, "__RequestVerificationToken");
        using (var logout = await browser.PostAsync("/authentication/logout", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["__RequestVerificationToken"] = token }))) await AssertRedirect(logout);
        Assert.That(await browser.GetStringAsync("/authentication/login"), Does.Not.Contain("session-context"));
        using var replay = AnonymousClient(app);
        replay.DefaultRequestHeaders.Add("Cookie", copiedCookie);
        using (var rejected = await replay.GetAsync("/api/status")) await AssertAuthProblem(rejected, HttpStatusCode.Unauthorized, "login_required");
        await using var restarted = RealAuthentication(IPAddress.Loopback);
        using var fresh = AnonymousClient(restarted);
        using (var setup = await fresh.GetAsync("/authentication/setup")) Assert.That(await AssertRedirect(setup), Is.EqualTo("/authentication/login"));
        using (var login = await SignIn(fresh)) await AssertRedirect(login);
    }

    [TestCase("missing-peer")]
    [TestCase("remote-peer")]
    [TestCase("host")]
    [TestCase("origin")]
    [TestCase("cross-site")]
    public async Task Authentication_setup_rejects_missing_remote_or_spoofed_local_authority(string condition)
    {
        var peer = condition == "missing-peer" ? null : condition == "remote-peer" ? IPAddress.Parse("192.0.2.10") : IPAddress.Loopback;
        await using var app = RealAuthentication(peer);
        using var browser = AnonymousClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/authentication/setup");
        if (condition == "host") request.Headers.Host = "attacker.example";
        if (condition == "origin") request.Headers.Add("Origin", "http://attacker.example");
        if (condition == "cross-site") request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("X-Forwarded-For", "127.0.0.1");
        using var denied = await browser.SendAsync(request);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Api_only_authentication_distinguishes_setup_login_and_storage_outage_without_UI_redirects()
    {
        await using var app = RealAuthentication(IPAddress.Loopback, "api");
        using var browser = AnonymousClient(app);
        using (var response = await browser.GetAsync("/api/status"))
        {
            await AssertAuthProblem(response, HttpStatusCode.ServiceUnavailable, "engine_setup_required");
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("/authentication/setup"));
        }
        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IamAuthentication>().Bootstrap(LoginPassword, LoginPassword);
        using (var response = await browser.GetAsync("/api/status")) await AssertAuthProblem(response, HttpStatusCode.Unauthorized, "login_required");
        await using var offline = RealAuthentication(IPAddress.Loopback, "api", "Host=127.0.0.1;Port=1;Database=not_here;Username=none;Password=none;Timeout=1");
        using var disconnected = AnonymousClient(offline);
        using (var response = await disconnected.GetAsync("/api/status")) await AssertAuthProblem(response, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        using (var live = await disconnected.GetAsync("/livez")) Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Login_is_rate_limited_and_HTTPS_session_cookie_is_secure()
    {
        await using var app = RealAuthentication(IPAddress.Loopback);
        using var browser = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await InitializeAuthentication(browser);
        using (var login = await SignIn(browser))
        {
            await AssertRedirect(login);
            Assert.That(login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("DERP.Session=")).ToLowerInvariant(), Does.Contain("secure"));
        }
        using var other = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        for (var i = 0; i < 9; i++) using (var invalid = await SignIn(other, "wrong")) Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var limited = await SignIn(other, "wrong");
        await AssertAuthProblem(limited, HttpStatusCode.TooManyRequests, "authentication_rate_limited");
    }

    [Test]
    public async Task MCP_stays_local_non_browser_and_requires_completed_initialization()
    {
        await using var app = RealAuthentication(IPAddress.Loopback);
        using var browser = AnonymousClient(app);
        using (var before = await browser.GetAsync("/mcp")) await AssertAuthProblem(before, HttpStatusCode.ServiceUnavailable, "engine_setup_required");
        await InitializeAuthentication(browser);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp");
        request.Headers.Add("Origin", "http://localhost");
        using var denied = await browser.SendAsync(request);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private sealed class FailedSurface : DERP.Abstractions.Modules.IModuleSurfaceProvider
    {
        public Task<DERP.Abstractions.Modules.ModuleSurfaceSet> GetSurfaces(DERP.Abstractions.Modules.ModuleDefinition module, CancellationToken ct = default) =>
            throw new Exception("Private infrastructure diagnostic must never reach HTTP.");
    }
    [Test]
    public async Task Unexpected_HTTP_errors_are_sanitized_problem_details_even_in_Development()
    {
        await using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<DERP.Abstractions.Modules.IModuleSurfaceProvider, FailedSurface>()));
        using var browser = AnonymousClient(failing);
        using var response = await browser.GetAsync("/api/modules/DERP.IAM/surface");
        await AssertAuthProblem(response, HttpStatusCode.InternalServerError, "request_failed");
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("Private infrastructure")
            .And.Not.Contain("StackTrace").And.Not.Contain("Exception"));
    }

    [Test]
    public async Task Authenticated_session_rechecks_account_state_and_rejects_external_return_urls()
    {
        await using var app = RealAuthentication(IPAddress.Loopback);
        using var browser = AnonymousClient(app);
        await InitializeAuthentication(browser);
        using (var login = await AuthenticationPost(browser, "/authentication/login?returnUrl=https://attacker.example", new()
        { ["UserName"] = "sa", ["Password"] = LoginPassword, ["ReturnUrl"] = "https://attacker.example" }))
            Assert.That(await AssertRedirect(login), Is.EqualTo("/"));
        await using var db = new IamDbContext(ModuleContexts.Options<IamDbContext>("IAM", connectionString));
        var user = await db.Users.SingleAsync(); user.IsActive = false; await db.SaveChangesAsync();
        using var response = await browser.GetAsync("/api/status");
        await AssertAuthProblem(response, HttpStatusCode.Unauthorized, "login_required");
    }
}
