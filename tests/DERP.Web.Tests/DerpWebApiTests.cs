using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace DERP.Web.Tests;

public sealed class DerpWebApiTests
{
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

        var check = document.RootElement.GetProperty("checks")[0];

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

    private const string UnavailablePostgresConnectionString =
        "Host=127.0.0.1;Port=1;Database=derp_test;Username=derp;Password=derp;Timeout=1;Command Timeout=1";

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }

    private sealed class DerpWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly IReadOnlyDictionary<string, string?> configurationOverrides;

        public DerpWebApplicationFactory(IReadOnlyDictionary<string, string?>? configurationOverrides = null)
        {
            this.configurationOverrides = configurationOverrides ?? new Dictionary<string, string?>();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(GetWebProjectPath());
            builder.UseEnvironment("Development");

            if (configurationOverrides.Count > 0)
            {
                builder.ConfigureAppConfiguration((_, configurationBuilder) =>
                    configurationBuilder.AddInMemoryCollection(configurationOverrides));
            }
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

            return Path.Combine(directory.FullName, "src", "DERP.Web");
        }
    }
}
