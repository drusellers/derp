using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static PlacementWrite LayoutPlacement(string widget, int order = 0, bool visible = true, object? config = null) =>
        new(Guid.NewGuid(), widget, "main", order, JsonSerializer.SerializeToElement(config ?? new { }), IsVisible: visible);
    private static SaveScreenLayout LayoutRequest(string name, params PlacementWrite[] placements) =>
        new(ScreenKeys.CustomerDetail, name, true, null, placements);
    private async Task LayoutToken(HttpClient browser)
    {
        if (browser.DefaultRequestHeaders.Contains("X-CSRF-TOKEN")) return;
        using var tokens = await browser.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        browser.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
    }
    private async Task<LayoutSnapshot> SaveLayout(Guid id, SaveScreenLayout request)
    {
        await LayoutToken(client);
        using var response = await client.PutAsJsonAsync("/api/ui/layouts/" + id, request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return json!.RootElement.GetProperty("data").Deserialize<LayoutSnapshot>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
    private async Task LayoutSql(string sql, Guid id)
    {
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection); command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
    }

    [Test]
    public async Task Saved_layout_API_reorders_configures_hides_and_falls_back_without_changing_the_editor()
    {
        var id = Guid.NewGuid();
        var customer = LayoutPlacement("sales.customer-details", 20, config: new { showContactDetails = false }) with { ColumnSpan = 6 };
        var ar = LayoutPlacement("receivables.customer-terms", 10, config: new { showCreditLimit = false }) with { ColumnSpan = 6, ColumnStart = 7 };
        var request = LayoutRequest("Compact", customer, ar);
        using (var noToken = await client.PutAsJsonAsync("/api/ui/layouts/" + id, request))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var saved = await SaveLayout(id, request);
        Assert.That(saved.Scope, Is.EqualTo("global")); Assert.That(saved.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
        Assert.That(saved.Version, Is.Not.EqualTo(Guid.Empty));
        using (var get = await client.GetAsync("/api/ui/layouts/" + id)) Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var list = await client.GetAsync("/api/ui/screens/" + ScreenKeys.CustomerDetail + "/layouts"))
            Assert.That(await list.Content.ReadAsStringAsync(), Does.Contain(id.ToString()));
        var rendered = await CapturePhaseThree(_ => { }, requests: 2);
        Assert.That(rendered.Html.IndexOf("data-widget-key=\"receivables.customer-terms\"", StringComparison.Ordinal),
            Is.LessThan(rendered.Html.IndexOf("data-widget-key=\"sales.customer-details\"", StringComparison.Ordinal)));
        Assert.That(rendered.Html, Does.Not.Contain("<dt>Primary contact</dt>").And.Not.Contain("<dt>Credit limit</dt>"));
        Assert.That(rendered.Html, Does.Contain("screen-region-widgets").And.Contain("grid-column: 7 / span 6").And.Contain(ar.Id.ToString()));
        Assert.That(rendered.Traces[0].LayoutKey, Is.EqualTo("database." + id.ToString("N")));
        Assert.That(rendered.Traces[0].LayoutCacheHit, Is.False); Assert.That(rendered.Traces[1].LayoutCacheHit, Is.True);
        Assert.That(rendered.Traces[0].Sql!.CommandCount, Is.EqualTo(5)); Assert.That(rendered.Traces[1].Sql!.CommandCount, Is.EqualTo(4));
        Assert.That(rendered.Traces[1].LayoutVersion, Is.EqualTo(saved.Version.ToString()));
        Assert.That(rendered.Traces[1].Decisions.Select(d => d.PlacementId), Is.EquivalentTo(new[] { customer.Id.ToString(), ar.Id.ToString() }));

        var tiny = await CapturePhaseThree(s => s.PostConfigure<DERP.Web.Diagnostics.DiagnosticOptions>(o => o.MaximumSpans = 1));
        Assert.That(tiny.Traces.Single().LayoutKey, Is.EqualTo("database." + id.ToString("N")));
        Assert.That(tiny.Traces.Single().LayoutVersion, Is.EqualTo(saved.Version.ToString()));
        saved = await SaveLayout(id, request with { ExpectedVersion = saved.Version, Placements = [customer, ar with { IsVisible = false }] });
        var hidden = await CapturePhaseThree(services => { services.RemoveAll<IOperationAuthorizer>(); services.AddSingleton<IOperationAuthorizer, ArMustNotBeAuthorized>(); });
        Assert.That(hidden.Traces.Single().Decisions.Single(d => d.WidgetKey == ar.WidgetKey).Code, Is.EqualTo("HiddenByLayout"));
        Assert.That(hidden.Traces.Single().DataReads!.Misses, Is.EqualTo(1));
        await SaveLayout(id, request with { ExpectedVersion = saved.Version, IsDefault = false });
        var fallback = await CapturePhaseThree(_ => { });
        Assert.That(fallback.Traces.Single().LayoutKey, Is.EqualTo("code.default"));
        Assert.That(fallback.Html, Does.Contain("<dt>Primary contact</dt>").And.Contain("<dt>Credit limit</dt>"));
        var editor = CustomerTabPath(await Master("customers", null, "Conventional editor"));
        Assert.That(await client.GetStringAsync(editor + "/edit"), Does.Contain("Input.Name").And.Not.Contain("screen-region-widgets"));
    }

    [Test]
    public async Task Saved_layout_concurrency_default_switching_and_failed_writes_are_atomic()
    {
        var firstId = Guid.NewGuid(); var secondId = Guid.NewGuid();
        var firstRequest = LayoutRequest("First", LayoutPlacement("sales.customer-details"));
        var first = await SaveLayout(firstId, firstRequest);
        var secondRequest = LayoutRequest("Second", LayoutPlacement("receivables.customer-terms")) with { IsDefault = false };
        var second = await SaveLayout(secondId, secondRequest);
        await using (var restrictedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer>(new ProtectLayout(firstId)); })))
        {
            using var restrictedBrowser = restrictedHost.CreateClient(); await LayoutToken(restrictedBrowser);
            using var switchDenied = await restrictedBrowser.PutAsJsonAsync("/api/ui/layouts/" + secondId,
                secondRequest with { ExpectedVersion = second.Version, IsDefault = true });
            Assert.That(switchDenied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
        using (var duplicateName = await client.PutAsJsonAsync("/api/ui/layouts/" + secondId,
            secondRequest with { Name = "First", ExpectedVersion = second.Version, IsDefault = true }))
            Assert.That(duplicateName.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.That(await store.Selection(ScreenKeys.CustomerDetail, default), Is.EqualTo(new LayoutSelection(first.Id, first.Version)));
        using (var foreignPlacement = await client.PutAsJsonAsync("/api/ui/layouts/" + secondId,
            secondRequest with { ExpectedVersion = second.Version, IsDefault = true, Placements = firstRequest.Placements }))
            Assert.That(foreignPlacement.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await store.Selection(ScreenKeys.CustomerDetail, default), Is.EqualTo(new LayoutSelection(first.Id, first.Version)));
        second = await SaveLayout(secondId, secondRequest with { ExpectedVersion = second.Version, IsDefault = true });
        Assert.That((await store.Get(firstId, default)).IsDefault, Is.False);
        Assert.That((await store.Get(firstId, default)).Version, Is.Not.EqualTo(first.Version));
        using (var stale = await client.PutAsJsonAsync("/api/ui/layouts/" + firstId, firstRequest with { ExpectedVersion = first.Version }))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var results = await Task.WhenAll(client.PutAsJsonAsync("/api/ui/layouts/" + secondId, secondRequest with { ExpectedVersion = second.Version, Name = "Race A", IsDefault = true }),
            client.PutAsJsonAsync("/api/ui/layouts/" + secondId, secondRequest with { ExpectedVersion = second.Version, Name = "Race B", IsDefault = true }));
        try { Assert.That(results.Select(r => r.StatusCode), Is.EquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict })); }
        finally { foreach (var response in results) response.Dispose(); }
        var bad = firstRequest with { Placements = [firstRequest.Placements[0] with { Configuration = JsonSerializer.SerializeToElement(new { customerId = Guid.NewGuid() }) }] };
        using var unknownConfiguration = await client.PutAsJsonAsync("/api/ui/layouts/" + Guid.NewGuid(), bad);
        Assert.That(unknownConfiguration.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private sealed class ProtectLayout(Guid protectedId) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ManageScreenLayouts" || resourceId != protectedId);
    }
    private sealed class DenyLayoutManagement : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation is not ("ReadScreenLayouts" or "ManageScreenLayouts"));
    }
    [Test]
    public async Task Saved_layout_management_permissions_are_independent_of_screen_and_widget_permissions()
    {
        var id = Guid.NewGuid(); var request = LayoutRequest("Authorized reader", LayoutPlacement("sales.customer-details"));
        await SaveLayout(id, request);
        await using var deniedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyLayoutManagement>(); }));
        using var browser = deniedHost.CreateClient(); await LayoutToken(browser);
        using (var get = await browser.GetAsync("/api/ui/layouts/" + id)) Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using (var list = await browser.GetAsync("/api/ui/screens/" + ScreenKeys.CustomerDetail + "/layouts")) Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using (var put = await browser.PutAsJsonAsync("/api/ui/layouts/" + Guid.NewGuid(), request)) Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var scope = deniedHost.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await store.Save(Guid.NewGuid(), request, default));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await store.Get(id, default));
        var rendered = await CapturePhaseThree(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyLayoutManagement>(); }, requests: 2);
        Assert.That(rendered.Traces[1].LayoutCacheHit, Is.True);
        Assert.That(rendered.Traces[1].Decisions.Single().Code, Is.EqualTo("Included"));
        var customerPath = CustomerTabPath(await Master("customers", null, "Permission fixture"));
        await using var noCustomerHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyCustomer>(); }));
        using var noCustomerBrowser = noCustomerHost.CreateClient();
        using var deniedScreen = await noCustomerBrowser.GetAsync(customerPath + "/detail");
        Assert.That(deniedScreen.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Saved_layout_payloads_in_two_hosts_refresh_after_API_SQL_edits_and_selection_changes()
    {
        var id = Guid.NewGuid(); var p = LayoutPlacement("sales.customer-details"); var request = LayoutRequest("Shared", p);
        var saved = await SaveLayout(id, request);
        await using var otherHost = factory.WithWebHostBuilder(_ => { }); using var otherBrowser = otherHost.CreateClient();
        await using var scope1 = factory.Services.CreateAsyncScope(); await using var scope2 = otherHost.Services.CreateAsyncScope();
        var a = scope1.ServiceProvider.GetRequiredService<ScreenLayoutResolver>(); var b = scope2.ServiceProvider.GetRequiredService<ScreenLayoutResolver>();
        Assert.That((await a.Resolve(ScreenKeys.CustomerDetail, default)).CacheHit, Is.False);
        Assert.That((await b.Resolve(ScreenKeys.CustomerDetail, default)).CacheHit, Is.False);
        Assert.That((await a.Resolve(ScreenKeys.CustomerDetail, default)).CacheHit, Is.True);
        Assert.That((await b.Resolve(ScreenKeys.CustomerDetail, default)).CacheHit, Is.True);
        saved = await SaveLayout(id, request with { ExpectedVersion = saved.Version, Placements = [p with { IsVisible = false }] });
        foreach (var resolver in new[] { a, b })
        {
            var updated = await resolver.Resolve(ScreenKeys.CustomerDetail, default);
            Assert.That(updated.Version, Is.EqualTo(saved.Version)); Assert.That(updated.CacheHit, Is.False); Assert.That(updated.Placements.Single().IsVisible, Is.False);
        }
        await LayoutSql("UPDATE ui.widget_placements SET is_visible = true WHERE id = @id", p.Id);
        foreach (var resolver in new[] { a, b })
        {
            var updated = await resolver.Resolve(ScreenKeys.CustomerDetail, default);
            Assert.That(updated.Version, Is.Not.EqualTo(saved.Version)); Assert.That(updated.CacheHit, Is.False); Assert.That(updated.Placements.Single().IsVisible, Is.True);
        }
        await LayoutSql("UPDATE ui.screen_layouts SET is_default = false WHERE id = @id", id);
        foreach (var resolver in new[] { a, b }) Assert.That((await resolver.Resolve(ScreenKeys.CustomerDetail, default)).Key, Is.EqualTo("code.default"));
        var alternativeId = Guid.NewGuid(); await SaveLayout(alternativeId, LayoutRequest("Alternative", LayoutPlacement("receivables.customer-terms")));
        foreach (var resolver in new[] { a, b }) Assert.That((await resolver.Resolve(ScreenKeys.CustomerDetail, default)).Key, Is.EqualTo("database." + alternativeId.ToString("N")));
        await LayoutSql("TRUNCATE ui.widget_placements; SELECT @id", alternativeId);
        foreach (var resolver in new[] { a, b })
        {
            var empty = await resolver.Resolve(ScreenKeys.CustomerDetail, default);
            Assert.That(empty.CacheHit, Is.False); Assert.That(empty.Persisted, Is.True); Assert.That(empty.Placements, Is.Empty);
        }
    }

    [Test]
    public async Task Saved_layout_database_constraints_deep_JSON_and_guarded_down_migration()
    {
        var id = Guid.NewGuid(); var p = LayoutPlacement("sales.customer-details");
        var saved = await SaveLayout(id, LayoutRequest("Constraints", p));
        foreach (var mutation in new[] { "configuration = '[]'::jsonb", "configuration_version = 0",
            "column_span = 13", "column_start = 2147483647", "row_start = 2147483647", "row_span = 0" })
        {
            var error = Assert.ThrowsAsync<PostgresException>(async () => await LayoutSql("UPDATE ui.widget_placements SET " + mutation + " WHERE id = @id", p.Id));
            Assert.That(error!.SqlState, Is.EqualTo("23514"));
        }
        var duplicateDefault = Assert.ThrowsAsync<PostgresException>(async () => await LayoutSql("""
            INSERT INTO ui.screen_layouts (id, screen_key, name, scope, is_default, created_at)
            SELECT gen_random_uuid(), screen_key, 'Duplicate default', scope, true, now() FROM ui.screen_layouts WHERE id = @id
            """, id));
        Assert.That(duplicateDefault!.SqlState, Is.EqualTo("23505"));
        var orphan = Assert.ThrowsAsync<PostgresException>(async () => await LayoutSql("UPDATE ui.widget_placements SET layout_id = gen_random_uuid() WHERE id = @id", p.Id));
        Assert.That(orphan!.SqlState, Is.EqualTo("23503"));
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.That((await store.Get(id, default)).Version, Is.EqualTo(saved.Version), "Rejected changes must roll back revisions.");
        await LayoutSql("""UPDATE ui.widget_placements SET configuration = (repeat('{"nested":', 70) || 'true' || repeat('}', 70))::jsonb WHERE id = @id""", p.Id);
        var invalid = await CapturePhaseThree(_ => { });
        Assert.That(invalid.Traces.Single().Decisions.Single().Code, Is.EqualTo("ConfigurationInvalid"));
        await using var context = new UiDbContext(DERP.Migrations.ModuleContexts.Options<UiDbContext>("ui", connectionString));
        var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(context);
        Assert.ThrowsAsync<PostgresException>(async () => await migrator.MigrateAsync("0"));
        Assert.That((await store.Get(id, default)).Id, Is.EqualTo(id));
        await LayoutSql("DELETE FROM ui.screen_layouts WHERE id = @id", id);
        await migrator.MigrateAsync("0");
        await migrator.MigrateAsync();
        Assert.That(await store.Selection(ScreenKeys.CustomerDetail, default), Is.Null);
    }

    [Test]
    public async Task Saved_layout_removed_invalid_hidden_and_duplicate_occurrences_are_explained_without_loading_excluded_widgets()
    {
        var placements = Enumerable.Range(0, 7).Select(i => LayoutPlacement("receivables.customer-terms", i)).ToArray();
        await SaveLayout(Guid.NewGuid(), LayoutRequest("Survives code changes", placements));
        await LayoutSql("UPDATE ui.widget_placements SET widget_key = 'retired.widget' WHERE id = @id", placements[2].Id);
        await LayoutSql("UPDATE ui.widget_placements SET configuration_version = 2 WHERE id = @id", placements[3].Id);
        await LayoutSql("UPDATE ui.widget_placements SET region_key = 'retired-region' WHERE id = @id", placements[4].Id);
        await LayoutSql("UPDATE ui.widget_placements SET is_visible = false WHERE id = @id", placements[5].Id);
        await LayoutSql("UPDATE ui.widget_placements SET configuration = '{\"showCreditLimit\":\"not-a-boolean\"}'::jsonb WHERE id = @id", placements[6].Id);
        var rendered = await CapturePhaseThree(_ => { }); var trace = rendered.Traces.Single();
        Assert.That(trace.Decisions.Select(d => d.Code), Is.EqualTo(new[] { "Included", "Included", "DefinitionMissing", "ConfigurationInvalid", "RegionMismatch", "HiddenByLayout", "ConfigurationInvalid" }));
        Assert.That(trace.Sql!.CommandCount, Is.EqualTo(5)); Assert.That(trace.DataReads!.Misses, Is.EqualTo(2)); Assert.That(trace.DataReads.Hits, Is.EqualTo(1));
        var denied = await CapturePhaseThree(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyArTerms>(); }, requests: 2);
        Assert.That(denied.Traces[1].LayoutCacheHit, Is.True);
        Assert.That(denied.Traces[1].Decisions.Count(d => d.Code == "PermissionDenied"), Is.EqualTo(2));
        Assert.That(denied.Traces[1].DataReads!.Misses, Is.EqualTo(1));
    }
}
