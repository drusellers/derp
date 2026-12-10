using DERP.Web.Widgets.Customers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.UserInterfaceManagement;
using DERP.Web.Diagnostics;
using DERP.Web.Processes;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static string RoleLayoutPath(string role = "accounting", string screen = CustomerScreens.Detail) =>
        $"/api/ui/screens/{screen}/roles/{role}/layout";
    private async Task<RoleLayoutBinding> BindRole(Guid? layoutId, Guid? version = null, string role = "accounting")
    {
        await LayoutToken(client);
        using var response = await client.PutAsJsonAsync(RoleLayoutPath(role), new SaveRoleLayoutOverride(layoutId, version));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return json!.RootElement.GetProperty("data").Deserialize<RoleLayoutBinding>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
    private async Task SelectWorkRole(HttpClient browser, string role)
    {
        await LayoutToken(browser);
        using var response = await browser.PostAsync("/open-work?handler=SelectRole", new FormUrlEncodedContent(new Dictionary<string, string> { ["workspaceRole"] = role }));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/open-work?role=" + role));
    }
    private WebApplicationFactory<Program> RoleTraceHost(Action<IServiceCollection>? configure = null) =>
        factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.PostConfigure<DiagnosticOptions>(o => o.Enabled = true);
            s.AddTransient<IStartupFilter, LoopbackPeer>();
            configure?.Invoke(s);
        }));
    private static HttpClient RoleBrowser(WebApplicationFactory<Program> host) => host.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });
    private static async Task<(TraceSnapshot Trace, string Html)> RoleTrace(HttpClient browser, string editor, string query = "")
    {
        var html = await browser.GetStringAsync(editor + "/detail?debug&grid" + query);
        var id = Regex.Match(html, "data-trace-id=\"([a-f0-9]{32})\"").Groups[1].Value;
        Assert.That(id, Has.Length.EqualTo(32));
        for (var attempt = 0; attempt < 20; attempt++)
        {
            using var response = await browser.GetAsync("/api/_diagnostics/traces/" + id);
            Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.Accepted));
            var trace = await response.Content.ReadFromJsonAsync<TraceSnapshot>();
            if (response.StatusCode == HttpStatusCode.OK) return (trace!, html);
            await Task.Delay(25);
        }
        throw new AssertionException("Trace did not complete.");
    }

    [Test]
    public async Task Role_layout_native_Work_as_cookie_selects_override_then_global_then_code_without_merging()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Role preference customer"));
        var globalId = Guid.NewGuid(); var accountingId = Guid.NewGuid();
        var globalRequest = LayoutRequest("General", LayoutPlacement("sales.customer-details"));
        var global = await SaveLayout(globalId, globalRequest);
        await SaveLayout(accountingId, LayoutRequest("Accounting", LayoutPlacement("receivables.customer-terms")) with { IsDefault = false });
        var binding = await BindRole(accountingId);
        await using var host = RoleTraceHost(); using var browser = RoleBrowser(host);
        var sales = await RoleTrace(browser, editor);
        Assert.That(sales.Trace.WorkspaceRole, Is.EqualTo("sales")); Assert.That(sales.Trace.LayoutSource, Is.EqualTo("global"));
        Assert.That(sales.Trace.LayoutKey, Is.EqualTo("database." + globalId.ToString("N")));
        await SelectWorkRole(browser, "accounting");
        Assert.That(await browser.GetStringAsync("/open-work?role=accounting"), Does.Not.Contain("Work unavailable."));
        var accounting = await RoleTrace(browser, editor, "&role=sales"); // Only Open Work accepts role query overrides.
        Assert.That(accounting.Html, Does.Contain("value=\"accounting\" selected=\"selected\""));
        Assert.That(accounting.Trace.WorkspaceRole, Is.EqualTo("accounting")); Assert.That(accounting.Trace.LayoutSource, Is.EqualTo("role"));
        Assert.That(accounting.Trace.LayoutKey, Is.EqualTo("database." + accountingId.ToString("N")));
        Assert.That(accounting.Trace.Decisions.Select(d => d.WidgetKey), Is.EqualTo(new[] { "receivables.customer-terms" }));
        Assert.That(accounting.Trace.Sql!.CommandCount, Is.EqualTo(5));
        var warm = await RoleTrace(browser, editor);
        Assert.That(warm.Trace.LayoutCacheHit, Is.True); Assert.That(warm.Trace.Sql!.CommandCount, Is.EqualTo(4));
        await SelectWorkRole(browser, "warehouse");
        var warehouse = await RoleTrace(browser, editor);
        Assert.That(warehouse.Trace.LayoutSource, Is.EqualTo("global")); Assert.That(warehouse.Trace.LayoutCacheHit, Is.True);
        Assert.That(warehouse.Trace.Decisions.Select(d => d.WidgetKey), Is.EqualTo(new[] { "sales.customer-details" }));
        // Assignment does not edit template contents/default flags or Versions.
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.That((await store.Get(globalId, default)).Version, Is.EqualTo(global.Version));
        Assert.That((await store.Get(accountingId, default)).IsDefault, Is.False);
        await SaveLayout(globalId, globalRequest with { ExpectedVersion = global.Version, IsDefault = false });
        Assert.That((await RoleTrace(browser, editor)).Trace.LayoutSource, Is.EqualTo("code"));
        await SelectWorkRole(browser, "accounting");
        Assert.That((await RoleTrace(browser, editor)).Trace.LayoutSource, Is.EqualTo("role"));
        var emptyId = Guid.NewGuid(); await SaveLayout(emptyId, LayoutRequest("Empty role view") with { IsDefault = false });
        binding = await BindRole(emptyId, binding.Version);
        var empty = await RoleTrace(browser, editor);
        Assert.That(empty.Trace.LayoutSource, Is.EqualTo("role")); Assert.That(empty.Trace.Decisions, Is.Empty);
        Assert.That(empty.Html, Does.Not.Contain("data-widget-key="));
        binding = await BindRole(null, binding.Version);
        var inherited = await RoleTrace(browser, editor);
        Assert.That(inherited.Trace.LayoutSource, Is.EqualTo("code")); Assert.That(inherited.Trace.Decisions, Has.Count.EqualTo(3));
        Assert.That(inherited.Trace.Decisions.Single(d => d.ProcessKey == "order-to-cash").Code, Is.EqualTo("Included"));
        Assert.That(binding.Version, Is.Not.Null, "Clear retains a concurrency tombstone.");
        await BindRole(accountingId, role: "sales");
        using var invalidCookie = RoleBrowser(host);
        invalidCookie.DefaultRequestHeaders.Add("Cookie", WorkspaceRole.CookieName + "=invalid");
        var defaultRole = (await RoleTrace(invalidCookie, editor)).Trace;
        Assert.That(defaultRole.WorkspaceRole, Is.EqualTo("sales"));
        Assert.That(defaultRole.LayoutKey, Is.EqualTo("database." + accountingId.ToString("N")), "Invalid cookie uses the same default Sales preference as the header.");
    }

    [Test]
    public async Task Role_layout_API_requires_antiforgery_known_roles_valid_target_and_optimistic_concurrency()
    {
        var id = Guid.NewGuid(); await SaveLayout(id, LayoutRequest("Assignable", LayoutPlacement("sales.customer-details")) with { IsDefault = false });
        using var clean = factory.CreateClient();
        using (var noToken = await clean.PutAsJsonAsync(RoleLayoutPath(), new SaveRoleLayoutOverride(id, null)))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var initial = await client.GetFromJsonAsync<JsonDocument>(RoleLayoutPath()))
            Assert.That(initial!.RootElement.GetProperty("data").Deserialize<RoleLayoutBinding>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Version, Is.Null);
        var first = await BindRole(id);
        using (var stale = await client.PutAsJsonAsync(RoleLayoutPath(), new SaveRoleLayoutOverride(id, null)))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        foreach (var path in new[] { RoleLayoutPath("Accounting"), RoleLayoutPath("unknown"), RoleLayoutPath(screen: "unknown.screen") })
        {
            using var bad = await client.PutAsJsonAsync(path, new SaveRoleLayoutOverride(id, null));
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        using (var missingTarget = await client.PutAsJsonAsync(RoleLayoutPath("sales"), new SaveRoleLayoutOverride(Guid.NewGuid(), null)))
            Assert.That(missingTarget.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var unknownFields = await client.PutAsJsonAsync(RoleLayoutPath("sales"), new { layoutId = id, expectedVersion = (Guid?)null, permission = "Admin" }))
            Assert.That(unknownFields.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var outcomes = await Task.WhenAll(client.PutAsJsonAsync(RoleLayoutPath(), new SaveRoleLayoutOverride(null, first.Version)),
            client.PutAsJsonAsync(RoleLayoutPath(), new SaveRoleLayoutOverride(id, first.Version)));
        try { Assert.That(outcomes.Select(o => o.StatusCode), Is.EquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict })); }
        finally { foreach (var outcome in outcomes) outcome.Dispose(); }
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var current = await store.GetRoleOverride(CustomerScreens.Detail, "accounting", default);
        var cleared = await BindRole(null, current.Version);
        using (var recreateWithNull = await client.PutAsJsonAsync(RoleLayoutPath(), new SaveRoleLayoutOverride(id, null)))
            Assert.That(recreateWithNull.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var reassigned = await BindRole(id, cleared.Version);
        Assert.That(reassigned.Version, Is.Not.EqualTo(cleared.Version));
        var crossScreenId = Guid.NewGuid();
        await LayoutSql("INSERT INTO ui.screen_layouts (id, screen_key, name, scope, is_default, created_at) VALUES (@id,'other.screen','Other','global',false,now())", crossScreenId);
        using (var crossScreen = await client.PutAsJsonAsync(RoleLayoutPath("sales"), new SaveRoleLayoutOverride(crossScreenId, null)))
            Assert.That(crossScreen.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var fk = Assert.ThrowsAsync<PostgresException>(async () => await LayoutSql("UPDATE ui.role_layout_overrides SET layout_id=@id WHERE role_key='accounting'", crossScreenId));
        Assert.That(fk!.SqlState, Is.EqualTo("23503"));
        var duplicate = Assert.ThrowsAsync<PostgresException>(async () => await LayoutSql("INSERT INTO ui.role_layout_overrides (id,screen_key,role_key,layout_id,created_at) SELECT gen_random_uuid(),screen_key,role_key,@id,now() FROM ui.role_layout_overrides WHERE role_key='accounting'", id));
        Assert.That(duplicate!.SqlState, Is.EqualTo("23505"));
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        var row = await db.RoleOverrides.SingleAsync();
        Assert.That(row.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId)); Assert.That(row.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
    }

    private sealed class DenyAssignedLayoutRead(Guid id) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ReadScreenLayouts" || resourceId != id);
    }
    [Test]
    public async Task Role_layout_Accounting_preference_grants_neither_management_nor_widget_or_feature_permissions()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Not an identity"));
        var id = Guid.NewGuid(); await SaveLayout(id, LayoutRequest("AR only", LayoutPlacement("receivables.customer-terms")) with { IsDefault = false });
        await BindRole(id);
        await using var deniedHost = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyLayoutManagement>(); });
        using var denied = RoleBrowser(deniedHost); await SelectWorkRole(denied, "accounting");
        using (var read = await denied.GetAsync(RoleLayoutPath())) Assert.That(read.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using (var put = await denied.PutAsJsonAsync(RoleLayoutPath("sales"), new SaveRoleLayoutOverride(id, null))) Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await RoleTrace(denied, editor)).Trace.LayoutSource, Is.EqualTo("role"), "Rendering public presentation metadata does not require setup-management access.");
        await using var scope = deniedHost.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await store.SaveRoleOverride(CustomerScreens.Detail, "sales", new(id, null), default));
        await using var noTargetReadHost = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer>(new DenyAssignedLayoutRead(id)); });
        using var noTargetRead = RoleBrowser(noTargetReadHost); await LayoutToken(noTargetRead);
        using (var put = await noTargetRead.PutAsJsonAsync(RoleLayoutPath("sales"), new SaveRoleLayoutOverride(id, null))) Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var noArHost = RoleTraceHost(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyArTerms>(); });
        using var noAr = RoleBrowser(noArHost); await SelectWorkRole(noAr, "accounting");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var trace = (await RoleTrace(noAr, editor)).Trace;
            Assert.That(trace.LayoutCacheHit, Is.EqualTo(attempt == 1));
            Assert.That(trace.Decisions.Single().Code, Is.EqualTo("PermissionDenied")); Assert.That(trace.DataReads!.Misses, Is.EqualTo(1));
        }
        await using var disabledHost = RoleTraceHost(s =>
        {
            s.RemoveAll<UiFeature>(); s.AddSingleton(new UiFeature("customers")); s.AddSingleton(new UiFeature("receivables", false));
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ArMustNotBeAuthorized>();
        });
        using var disabled = RoleBrowser(disabledHost); await SelectWorkRole(disabled, "accounting");
        Assert.That((await RoleTrace(disabled, editor)).Trace.Decisions.Single().Code, Is.EqualTo("FeatureDisabled"));
    }

    [Test]
    public async Task Role_layout_two_hosts_reprobe_assignments_after_API_SQL_and_clearing_without_role_leakage()
    {
        var editor = CustomerTabPath(await Master("customers", null, "Shared payload not shared role selection"));
        var globalId = Guid.NewGuid(); var alternative = Guid.NewGuid();
        await SaveLayout(globalId, LayoutRequest("Shared global", LayoutPlacement("sales.customer-details")));
        await SaveLayout(alternative, LayoutRequest("Role alternative", LayoutPlacement("receivables.customer-terms")) with { IsDefault = false });
        var binding = await BindRole(alternative);
        await using var a = RoleTraceHost(); await using var b = RoleTraceHost();
        using var browserA = RoleBrowser(a); using var browserB = RoleBrowser(b); using var sales = RoleBrowser(a);
        await SelectWorkRole(browserA, "accounting"); await SelectWorkRole(browserB, "accounting");
        foreach (var browser in new[] { browserA, browserB })
        {
            Assert.That((await RoleTrace(browser, editor)).Trace.LayoutKey, Is.EqualTo("database." + alternative.ToString("N")));
            Assert.That((await RoleTrace(browser, editor)).Trace.LayoutCacheHit, Is.True);
        }
        Assert.That((await RoleTrace(sales, editor)).Trace.LayoutKey, Is.EqualTo("database." + globalId.ToString("N")));
        binding = await BindRole(globalId, binding.Version);
        foreach (var browser in new[] { browserA, browserB })
        {
            var role = (await RoleTrace(browser, editor)).Trace;
            Assert.That(role.LayoutSource, Is.EqualTo("role")); Assert.That(role.LayoutKey, Is.EqualTo("database." + globalId.ToString("N")));
        }
        await LayoutSql("UPDATE ui.role_layout_overrides SET layout_id=@id WHERE role_key='accounting'", alternative);
        foreach (var browser in new[] { browserA, browserB }) Assert.That((await RoleTrace(browser, editor)).Trace.LayoutKey, Is.EqualTo("database." + alternative.ToString("N")));
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var sqlBinding = await store.GetRoleOverride(CustomerScreens.Detail, "accounting", default);
        Assert.That(sqlBinding.Version, Is.Not.EqualTo(binding.Version));
        await BindRole(null, sqlBinding.Version);
        foreach (var browser in new[] { browserA, browserB }) Assert.That((await RoleTrace(browser, editor)).Trace.LayoutSource, Is.EqualTo("global"));
        await LayoutSql("DELETE FROM ui.role_layout_overrides WHERE role_key='accounting'; SELECT @id", alternative);
        foreach (var browser in new[] { browserA, browserB }) Assert.That((await RoleTrace(browser, editor)).Trace.LayoutSource, Is.EqualTo("global"));
        await BindRole(alternative);
        await using var tinyHost = RoleTraceHost(s => s.PostConfigure<DiagnosticOptions>(o => o.MaximumSpans = 1));
        using var tiny = RoleBrowser(tinyHost); await SelectWorkRole(tiny, "accounting");
        var limited = (await RoleTrace(tiny, editor)).Trace;
        Assert.That(limited.WorkspaceRole, Is.EqualTo("accounting")); Assert.That(limited.LayoutSource, Is.EqualTo("role"));
        Assert.That(limited.Sql!.CommandCount, Is.EqualTo(5)); Assert.That(limited.DataReads!.Misses, Is.EqualTo(2));
    }

    [Test]
    public async Task Role_layout_migration_preserves_Phase_four_profiles_and_refuses_to_drop_assignments()
    {
        var id = Guid.NewGuid(); var saved = await SaveLayout(id, LayoutRequest("Retained", LayoutPlacement("sales.customer-details")));
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261202175742_ScreenLayouts");
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.That((await store.Get(id, default)).Version, Is.EqualTo(saved.Version));
        await migrator.MigrateAsync();
        var restored = await store.Get(id, default);
        Assert.That(restored.Version, Is.EqualTo(saved.Version)); Assert.That(restored.Placements.Single().Id, Is.EqualTo(saved.Placements.Single().Id));
        Assert.That((await store.GetRoleOverride(CustomerScreens.Detail, "accounting", default)).Version, Is.Null);
        var binding = await BindRole(id);
        Assert.ThrowsAsync<PostgresException>(async () => await migrator.MigrateAsync("20261202175742_ScreenLayouts"));
        Assert.That((await store.GetRoleOverride(CustomerScreens.Detail, "accounting", default)).Version, Is.EqualTo(binding.Version));
    }
}
