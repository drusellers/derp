using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Web.Logging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Serilog.Events;
using Serilog.Formatting.Compact;

using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class DerpWebApiTests
{
    [Test]
    public void Serilog_uses_rendered_compact_json_formatter_in_production()
    {
        var formatter = SerilogConfiguration.CreateProductionConsoleFormatter(new TestHostEnvironment("Production"));

        Assert.That(formatter, Is.TypeOf<RenderedCompactJsonFormatter>());
    }

    [Test]
    public void Serilog_uses_readable_console_output_outside_production()
    {
        var formatter = SerilogConfiguration.CreateProductionConsoleFormatter(new TestHostEnvironment("Development"));

        Assert.That(formatter, Is.Null);
    }

    [Test]
    public void Serilog_request_logging_keeps_health_probe_noise_at_debug_level()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/readyz";
        httpContext.Response.StatusCode = StatusCodes.Status200OK;

        var level = SerilogConfiguration.GetRequestLogLevel(httpContext, elapsedMilliseconds: 1, exception: null);

        Assert.That(level, Is.EqualTo(LogEventLevel.Debug));
    }

    [Test]
    public async Task System_logs_get_returns_current_dynamic_log_level_switches()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/system/logs");
        using var document = await ReadJsonAsync(response);

        var data = document.RootElement.GetProperty("data");
        var derpLevel = FindLogLevel(data, "DERP");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(data.GetProperty("allowedLevels").EnumerateArray().Select(level => level.GetString()), Does.Contain("Debug"));
            Assert.That(FindLogLevel(data, "Default").GetProperty("level").GetString(), Is.EqualTo("Information"));
            Assert.That(derpLevel.GetProperty("level").GetString(), Is.EqualTo("Debug"));
            Assert.That(derpLevel.GetProperty("isDefault").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task System_logs_post_updates_a_log_level_case_insensitively()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        await AddCsrf(client);
        using var response = await client.PostAsJsonAsync("/api/system/logs", new
        {
            source = "DERP",
            level = "verbose",
        });
        using var document = await ReadJsonAsync(response);

        var derpLevel = FindLogLevel(document.RootElement.GetProperty("data"), "DERP");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(derpLevel.GetProperty("level").GetString(), Is.EqualTo("Verbose"));
        });
    }

    [Test]
    public async Task System_logs_post_rejects_unknown_log_levels()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        await AddCsrf(client);
        using var response = await client.PostAsJsonAsync("/api/system/logs", new
        {
            source = "DERP",
            level = "chatty",
        });
        using var document = await ReadJsonAsync(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(document.RootElement.GetProperty("errors").GetProperty("level")[0].GetString(), Does.Contain("Verbose"));
        });
    }

    [Test]
    public async Task Api_root_returns_the_json_api_envelope()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api");
        using var document = await ReadJsonAsync(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(document.RootElement.GetProperty("data").GetProperty("name").GetString(), Is.EqualTo("DERP API"));
            Assert.That(document.RootElement.GetProperty("meta").GetProperty("schemaVersion").GetString(), Is.EqualTo("0.1"));
            Assert.That(document.RootElement.GetProperty("links").GetProperty("status").GetProperty("href").GetString(), Is.EqualTo("/api/status"));
        });
    }

    [Test]
    public async Task Api_status_reports_postgres_configuration_without_returning_the_connection_string()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/status");
        using var document = await ReadJsonAsync(response);

        var data = document.RootElement.GetProperty("data");
        var database = data.GetProperty("database");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(data.GetProperty("status").GetString(), Is.EqualTo("ok"));
            Assert.That(database.GetProperty("provider").GetString(), Is.EqualTo("PostgreSQL"));
            Assert.That(database.GetProperty("connectionStringConfigured").GetBoolean(), Is.True);
            Assert.That(document.RootElement.ToString(), Does.Not.Contain("Password=derp"));
        });
    }

    [Test]
    public async Task Livez_returns_healthy_without_requiring_postgres()
    {
        await using var factory = new DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = UnavailablePostgresConnectionString,
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/livez");
        using var document = await ReadJsonAsync(response);

        var check = document.RootElement.GetProperty("checks")[0];

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/health+json"));
            Assert.That(document.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
            Assert.That(check.GetProperty("name").GetString(), Is.EqualTo("self"));
        });
    }

    [Test]
    public async Task Readyz_returns_unhealthy_when_postgres_is_unavailable()
    {
        await using var factory = new DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = UnavailablePostgresConnectionString,
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/readyz");
        using var document = await ReadJsonAsync(response);

        var check = document.RootElement.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "postgresql");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/health+json"));
            Assert.That(document.RootElement.GetProperty("status").GetString(), Is.EqualTo("Unhealthy"));
            Assert.That(check.GetProperty("name").GetString(), Is.EqualTo("postgresql"));
            Assert.That(check.GetProperty("status").GetString(), Is.EqualTo("Unhealthy"));
        });
    }

    [Test]
    public async Task Api_schema_documents_the_initial_json_shape()
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/schema");
        using var document = await ReadJsonAsync(response);

        var envelope = document.RootElement.GetProperty("data").GetProperty("envelope");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(envelope.GetProperty("dataProperty").GetString(), Is.EqualTo("data"));
            Assert.That(envelope.GetProperty("metaProperty").GetString(), Is.EqualTo("meta"));
            Assert.That(envelope.GetProperty("linksProperty").GetString(), Is.EqualTo("links"));
            Assert.That(envelope.GetProperty("errorProperty").GetString(), Is.EqualTo("error"));
            Assert.That(envelope.GetProperty("propertyNamingPolicy").GetString(), Is.EqualTo("camelCase"));
        });
    }

    [TestCase("/")]
    [TestCase("/finance")]
    public async Task Razor_landing_pages_return_html(string path)
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
            Assert.That(html, Does.Contain("General Ledger"));
            Assert.That(html, Does.Contain("href=\"/finance/accounts\""));
        });
    }

    [TestCase("/system/logs", "text/html")]
    [TestCase("/finance/accounts/not-a-guid", "text/html")]
    [TestCase("/api/missing", "application/problem+json")]
    public async Task Missing_routes_preserve_html_and_api_boundaries(string path, string contentType)
    {
        await using var factory = new DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(contentType));
        });
    }

    private const string UnavailablePostgresConnectionString =
        "Host=127.0.0.1;Port=1;Database=derp_test;Username=derp;Password=derp;Timeout=1;Command Timeout=1";

    private static JsonElement FindLogLevel(JsonElement data, string source) =>
        data.GetProperty("minimumLevels")
            .EnumerateArray()
            .Single(level => string.Equals(level.GetProperty("source").GetString(), source, StringComparison.OrdinalIgnoreCase));

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "DERP.Web.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static async Task AddCsrf(HttpClient client)
    {
        using var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
    }

    internal sealed class DerpWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly IReadOnlyDictionary<string, string?> configurationOverrides;
        private readonly bool authenticatedFixture;
        internal LlmHttpTestHandler LlmRequests { get; } = new();

        public DerpWebApplicationFactory(IReadOnlyDictionary<string, string?>? configurationOverrides = null, bool authenticatedFixture = true)
        {
            this.authenticatedFixture = authenticatedFixture;
            this.configurationOverrides = configurationOverrides ?? new Dictionary<string, string?>();
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // Role selection happens before service/endpoint composition. Supply it as host bootstrap
            // configuration, not a late ConfigureAppConfiguration callback after roles are frozen.
            builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
                configurationOverrides.Where(pair => pair.Key.StartsWith("Runtime:", StringComparison.Ordinal))));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(GetWebProjectPath());
            builder.UseEnvironment("Development");
            // Catalog and explicit connection tests are deterministic; CI never calls paid providers.
            builder.ConfigureServices(services =>
            {
                if (authenticatedFixture) FixtureAuthentication.Add(services);
                // Database-free/owner-only fixtures use explicit public presentation defaults.
                // Full migrated write fixtures opt into the real UI store below.
                if (!configurationOverrides.ContainsKey("Test:PersistedWorkspaceNavigation")
                    && services.Any(s => s.ServiceType == typeof(DERP.UserInterfaceManagement.IWorkspaceNavigationRegistry)))
                    services.AddScoped<DERP.UserInterfaceManagement.IWorkspaceNavigationReader, CodeNavigationReader>();
                services.AddHttpClient("LlmCatalog").ConfigurePrimaryHttpMessageHandler(() => new LlmHttpTestHandler());
                services.AddHttpClient<DERP.Llm.LlmHealthCheck>().ConfigurePrimaryHttpMessageHandler(() => LlmRequests);
            });

            if (configurationOverrides.Count > 0)
            {
                builder.ConfigureAppConfiguration((_, configurationBuilder) =>
                    configurationBuilder.AddInMemoryCollection(configurationOverrides));
            }
        }

        private sealed class CodeNavigationReader(DERP.UserInterfaceManagement.IWorkspaceNavigationRegistry catalog) : DERP.UserInterfaceManagement.IWorkspaceNavigationReader
        {
            public Task<DERP.UserInterfaceManagement.WorkspaceNavigationSnapshot> Effective(CancellationToken ct) => Task.FromResult(
                new DERP.UserInterfaceManagement.WorkspaceNavigationSnapshot(null, catalog.Defaults));
        }

        private static string GetWebProjectPath()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "derp.slnx")))
            {
                directory = directory.Parent;
            }

            if (directory is null)
            {
                throw new DirectoryNotFoundException("Could not find the derp solution root.");
            }

            return Path.Combine(directory.FullName, "src", "hosts", "DERP.Host");
        }
    }
}
