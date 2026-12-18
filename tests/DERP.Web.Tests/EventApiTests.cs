using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;
using DERP.EventManagement;
using DERP.Migrations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

[TestFixture, NonParallelizable]
public sealed class EventApiTests
{
    public sealed record Fact(Guid EntityId) : IIntegrationEvent;
    public sealed class Producer : IModule
    {
        public ModuleDefinition Definition { get; } = new("event-test", "Tests.EventProducer", "Event test", "API test contract", "tests")
        { Events = [ModuleEvent.Publishes<Fact>("derp.tests.fact-recorded.v1", "Fact", "Test immutable fact", "tests.entity", ["tests.entity"])] };
    }
    public sealed class Handler : IEventHandler<Fact> { public Task Handle(EventContext context, Fact data, CancellationToken ct) => Task.CompletedTask; }
    public sealed class Consumer : IModule
    {
        public ModuleDefinition Definition { get; } = new("event-consumer", "Tests.EventConsumer", "Consumer", "API subscriber", "tests")
        { Events = [ModuleEvent.Consumes<Fact, Handler>("derp.tests.fact-recorded.v1", "tests.fact-reader")] };
    }
    private sealed class Actor : ICurrentActor { public string ActorId => "test-publisher"; }
    private sealed class Deny(params string[] permissions) : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(!permissions.Contains(operation)); }
    private string database = null!, adminConnection = null!, connection = null!;
    private DerpWebApiTests.DerpWebApplicationFactory factory = null!;
    private EventRegistry registry = null!;
    private Guid eventId;
    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        adminConnection = settings.ConnectionString; database = "derp_event_api_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(adminConnection)) { await admin.OpenAsync(); await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin); await create.ExecuteNonQueryAsync(); }
        settings.Database = database; connection = settings.ConnectionString;
        await using (var db = new EventDbContext(ModuleContexts.Options<EventDbContext>(EventDbContext.Schema, connection))) await db.Database.MigrateAsync();
        await using (var ui = new DERP.UI.UiDbContext(ModuleContexts.Options<DERP.UI.UiDbContext>(DERP.UI.UiDbContext.Schema, connection))) await ui.Database.MigrateAsync();
        registry = new([new Producer(), new Consumer()]);
        await using (var source = NpgsqlDataSource.Create(connection))
        await using (var native = await source.OpenConnectionAsync())
        await using (var tx = await native.BeginTransactionAsync())
        {
            var id = Guid.NewGuid();
            eventId = await new PostgresEventPublisherFactory(registry, new(registry), new Actor(), new LocalEventScopeProvider()).ForModule<Producer>()
                .Publish<Fact>(tx, "derp.tests.fact-recorded.v1", new(id, new(id), DateTimeOffset.UtcNow, Entities: [new("tests.entity", id)]));
            await tx.CommitAsync();
        }
        factory = new(new Dictionary<string, string?> { ["ConnectionStrings:Derp"] = connection });
    }
    [TearDown]
    public async Task TearDown()
    {
        if (factory is not null) await factory.DisposeAsync();
        if (database is null) return;
        await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
    }
    [Test]
    public async Task Event_API_filters_metadata_payload_trace_and_metrics_match_shared_services()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(registry)));
        using var client = host.CreateClient();
        foreach (var path in new[] { "/api/events/catalog", "/api/events/modules", "/api/events/topology", "/api/events?limit=1", "/api/events/" + eventId, "/api/events/" + eventId + "/trace", "/api/events/metrics", "/api/events/deliveries", "/api/events/subscriptions" })
        {
            using var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path + ": " + await response.Content.ReadAsStringAsync());
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        }
        using var list = JsonDocument.Parse(await client.GetStringAsync("/api/events?limit=1"));
        using var scope = host.Services.CreateScope(); var programmatic = await scope.ServiceProvider.GetRequiredService<EventQueries>().ListEvents(new(Limit: 1));
        Assert.That(list.RootElement.GetProperty("data").GetProperty("total").GetInt64(), Is.EqualTo(programmatic.Total));
        Assert.That(list.RootElement.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetGuid(), Is.EqualTo(eventId));
        Assert.That(await client.GetStringAsync("/api/events?limit=1"), Does.Not.Contain("envelope").And.Not.Contain("leaseToken"));
        using var detail = JsonDocument.Parse(await client.GetStringAsync("/api/events/" + eventId + "?includePayload=true"));
        Assert.That(detail.RootElement.GetProperty("data").GetProperty("envelope").GetProperty("data").TryGetProperty("entityId", out _), Is.True);
        Assert.That((await client.GetAsync("/api/events?limit=101")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.GetAsync("/api/events/" + Guid.NewGuid())).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
    [Test]
    public async Task API_and_MCP_cannot_bypass_independent_payload_and_history_permissions()
    {
        using var restricted = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.AddSingleton(registry); s.AddSingleton<IOperationAuthorizer>(new Deny("events.payload.read")); }));
        using var client = restricted.CreateClient();
        Assert.That((await client.GetAsync("/api/events/" + eventId)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await client.GetAsync("/api/events/" + eventId + "?includePayload=true")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var scope = restricted.Services.CreateScope();
        var tools = new DERP.Web.Mcp.EventTools(scope.ServiceProvider.GetRequiredService<EventCatalog>(), scope.ServiceProvider.GetRequiredService<EventQueries>());
        Assert.ThrowsAsync<ModelContextProtocol.McpException>(async () => await tools.Event(eventId, true));
        Assert.That((await tools.Events()).Total, Is.EqualTo(1));
        using var denied = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IOperationAuthorizer>(new Deny("events.history.read", "events.diagnostics.read", "events.deliveries.read", "events.subscriptions.read"))));
        using var deniedClient = denied.CreateClient();
        foreach (var path in new[] { "/api/events", "/api/events/metrics", "/api/events/deliveries", "/api/events/subscriptions" }) Assert.That((await deniedClient.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), path);
    }
    [Test]
    public async Task API_controls_commit_receipts_replay_results_and_return_conflicts_for_stale_revisions()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(registry)));
        using var client = host.CreateClient();
        using var scope = host.Services.CreateScope(); var queries = scope.ServiceProvider.GetRequiredService<EventQueries>();
        var subscription = await queries.GetSubscription("tests.fact-reader");
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        var body = new { commandId = Guid.NewGuid(), expectedRevision = subscription.Revision, reason = "Maintenance" };
        var path = "/api/events/subscriptions/" + subscription.Id + "/disable";
        using var response = await client.PostAsJsonAsync(path, body); Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var original = await response.Content.ReadAsStringAsync();
        using var replay = await client.PostAsJsonAsync(path, body);
        using var a = JsonDocument.Parse(original); using var b = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
        Assert.That(a.RootElement.GetProperty("data").GetProperty("revision").GetGuid(), Is.EqualTo(b.RootElement.GetProperty("data").GetProperty("revision").GetGuid()));
        using var stale = await client.PostAsJsonAsync(path, new { commandId = Guid.NewGuid(), expectedRevision = subscription.Revision, reason = "Stale update" });
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict)); Assert.That((await queries.GetSubscription("tests.fact-reader")).Enabled, Is.False);
    }

    [Test]
    public async Task Event_workspace_routes_render_shared_registered_widget_data_without_payloads_or_fake_activity()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(registry)));
        using var client = host.CreateClient();
        foreach (var route in new[] { "/administration/events", "/administration/events/catalog", "/administration/events/modules", "/administration/events/topology", "/administration/events/explorer", "/administration/events/subscriptions", "/administration/events/deliveries", "/administration/events/dead-letters" })
        {
            using var response = await client.GetAsync(route);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), route + ": " + await response.Content.ReadAsStringAsync());
            Assert.That(response.RequestMessage!.RequestUri!.AbsolutePath, Is.EqualTo(route));
            var html = await response.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("class=\"entity-tabs event-tabs\" aria-label=\"Event views\"").And.Not.Contain("Protected CloudEvent envelope"));
            if (route == "/administration/events")
                Assert.That(html, Does.Contain("data-event-health=\"idle\"").And.Contain("does not have its run grant"));
            else Assert.That(html, Does.Not.Contain("data-event-health"));
        }
        var detail = await client.GetStringAsync("/administration/events/explorer/" + eventId);
        Assert.That(detail, Does.Contain("derp.tests.fact-recorded.v1").And.Contain("Payload not requested"));
        var breadcrumb = System.Text.RegularExpressions.Regex.Match(detail, """<nav[^>]*aria-label="Breadcrumb"[^>]*>.*?</nav>""",
            System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.That(breadcrumb, Does.Contain("System Administration").And.Contain("href=\"/administration/events\">Events</a>")
            .And.Contain("href=\"/administration/events/explorer\">Explorer</a>").And.Contain("aria-current=\"page\">Event detail"));
        Assert.That(detail, Does.Contain("aria-current=\"location\" href=\"/administration/events/explorer\""));
        var trace = await client.GetStringAsync("/administration/events/explorer/" + eventId + "/trace");
        Assert.That(trace, Does.Contain("Actual causal trace"));
        await using var readScope = host.Services.CreateAsyncScope();
        var entity = (await readScope.ServiceProvider.GetRequiredService<EventQueries>().GetEvent(eventId)).Entities.Single();
        var history = await client.GetStringAsync("/administration/events/entities?EntityType=" + entity.EntityType + "&EntityId=" + entity.EntityId);
        Assert.That(history, Does.Contain("1 authorized matches").And.Contain("derp.tests.fact-recorded.v1"));
    }

    [Test]
    public async Task Split_events_host_heartbeat_is_not_reported_as_delivery_readiness()
    {
        await using (var runtime = new DERP.RuntimeManagement.RuntimeDbContext(
            ModuleContexts.Options<DERP.RuntimeManagement.RuntimeDbContext>("runtime", connection)))
            await runtime.Database.MigrateAsync();
        await using var split = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
            { ["ConnectionStrings:Derp"] = connection, ["Runtime:Roles"] = "ui" })
            .WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(registry)));
        using var client = split.CreateClient();
        var before = await client.GetStringAsync("/administration/events");
        Assert.That(before, Does.Contain("data-event-health=\"offline\"").And.Contain("No current worker heartbeat"));
        await using var source = NpgsqlDataSource.Create(connection);
        await new DERP.RuntimeManagement.RuntimeHeartbeat(source)
            .Record("event-health-test-worker", "worker", "1", new HashSet<string>(["events"]), default);
        var after = await client.GetStringAsync("/administration/events");
        Assert.That(after, Does.Contain("data-event-health=\"observed\"").And.Contain("Worker host seen")
            .And.Contain("does not verify that its delivery loop is polling").And.Not.Contain("data-event-health=\"running\""));
    }

    [Test]
    public async Task Event_pages_have_relevant_effective_filters_and_route_navigation_drops_unrelated_state()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(registry)));
        using var client = host.CreateClient();
        var catalog = await client.GetStringAsync("/administration/events/catalog?Search=fact&Module=event-test&Classification=Integration&ContractStatus=Active");
        Assert.That(catalog, Does.Contain("1 registered matches").And.Contain("name=\"Search\"").And.Contain("name=\"Module\""));
        foreach (var irrelevant in new[] { "From", "To", "Type", "CorrelationId", "EntityType", "EntityId", "Status", "DeliveryId", "IncludePayload", "tab" })
            Assert.That(catalog, Does.Not.Contain("name=\"" + irrelevant + "\""), irrelevant);
        Assert.That(catalog, Does.Contain("href=\"/administration/events/topology\"").And.Not.Contain("href=\"/administration/events?tab="));
        Assert.That(await client.GetStringAsync("/administration/events/catalog?Search=does-not-exist"), Does.Contain("0 registered matches"));
        Assert.That(await client.GetStringAsync("/administration/events/catalog?Module=event-consumer"), Does.Contain("0 registered matches"));
        var explorer = await client.GetStringAsync("/administration/events/explorer");
        Assert.That(explorer, Does.Contain("name=\"From\"").And.Contain("name=\"Type\"").And.Not.Contain("name=\"Status\""));
        var deliveries = await client.GetStringAsync("/administration/events/deliveries"); Assert.That(deliveries, Does.Contain("name=\"Status\""));
        var subscriptions = await client.GetStringAsync("/administration/events/subscriptions?Search=not-a-subscriber");
        Assert.That(subscriptions, Does.Contain("0 matches").And.Not.Contain("name=\"From\"").And.Not.Contain("name=\"IncludePayload\""));
        var modules = await client.GetStringAsync("/administration/events/modules"); Assert.That(modules, Does.Not.Contain("Apply filters"));
        using var legacy = await client.GetAsync("/events?tab=catalog&Search=fact&Status=processing");
        Assert.That(legacy.RequestMessage!.RequestUri!.AbsolutePath, Is.EqualTo("/administration/events/catalog"));
        Assert.That(legacy.RequestMessage.RequestUri.Query, Does.Contain("Search=fact").And.Not.Contain("Status").And.Not.Contain("tab="));
    }

    [Test]
    public async Task Legacy_event_bookmarks_redirect_but_mutations_do_not_and_unknown_details_are_not_found()
    {
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var legacy = await client.GetAsync("/events/explorer/" + eventId + "?Limit=5");
        Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.MovedPermanently));
        Assert.That(legacy.Headers.Location?.ToString(), Is.EqualTo("/administration/events/explorer/" + eventId + "?Limit=5"));
        using var missing = await client.GetAsync("/administration/events/explorer/" + Guid.NewGuid());
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var oldPost = await client.PostAsync("/events/control", new FormUrlEncodedContent([]));
        Assert.That(oldPost.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(oldPost.Headers.Location, Is.Null);
    }

    [Test]
    public async Task Event_workspace_denied_routes_and_mutations_do_not_bypass_shared_permissions_or_confirmation()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.AddSingleton(registry); s.AddSingleton<IOperationAuthorizer>(new Deny("events.history.read", "events.subscriptions.manage")); }));
        using var client = host.CreateClient();
        Assert.That((await client.GetAsync("/administration/events/explorer")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var html = await client.GetStringAsync("/administration/events/subscriptions");
        Assert.That(html, Does.Not.Contain("name=\"commandId\"").And.Not.Contain("Audit reason"));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var scope = host.Services.CreateScope(); var subscription = await scope.ServiceProvider.GetRequiredService<EventQueries>().GetSubscription("tests.fact-reader");
        var fields = new Dictionary<string, string> { ["operation"] = "disable", ["commandId"] = Guid.NewGuid().ToString(), ["targetId"] = subscription.Id.ToString(), ["expectedRevision"] = subscription.Revision.ToString(), ["reason"] = "Test", ["confirm"] = "false" };
        Assert.That((await client.PostAsync("/administration/events/control", new FormUrlEncodedContent(fields))).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        fields["confirm"] = "true";
        Assert.That((await client.PostAsync("/administration/events/control", new FormUrlEncodedContent(fields))).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task API_controls_require_antiforgery_and_never_offer_an_administrative_publish_endpoint()
    {
        using var client = factory.CreateClient();
        var body = new { commandId = Guid.NewGuid(), expectedRevision = Guid.NewGuid(), reason = "Test" };
        Assert.That((await client.PostAsJsonAsync("/api/events/subscriptions/" + Guid.NewGuid() + "/disable", body)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        Assert.That((await client.PostAsJsonAsync("/api/events", body)).StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }
}
