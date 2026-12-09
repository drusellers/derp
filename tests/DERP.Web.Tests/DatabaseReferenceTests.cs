using System.Net;
using DERP.Migrations;
using DERP.Web.Pages.Setup;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.Web.Tests;

public sealed class DatabaseReferenceTests
{
    [Test]
    public void Categories_cover_current_migration_schemas_without_inventing_deployed_schemas()
    {
        var contexts = ModuleContexts.CreateAll();
        try
        {
            var schemas = contexts.Select(c => c is SystemDbContext ? SystemDbContext.Schema : c.Model.GetDefaultSchema()).ToArray();
            Assert.That(DatabaseSchemaCatalog.Definitions.Select(d => d.Name), Is.Unique);
            Assert.That(schemas.Where(s => !DatabaseSchemaCatalog.Definitions.Any(d => d.Name == s)), Is.Empty);
            var groups = DatabaseSchemaCatalog.Categorize([
                new("IAM", 2, 0), new("stock", 3, 1), new("custom_extension", 0, 0), new("public", 0, 0)
            ]);
            Assert.That(groups.Single(g => g.Key == "platform").Schemas.Single().Schema.Name, Is.EqualTo("IAM"));
            Assert.That(groups.Single(g => g.Key == "business").Schemas.Single().Schema.Name, Is.EqualTo("stock"));
            Assert.That(groups.Single(g => g.Key == "read-models").Schemas, Is.Empty);
            Assert.That(groups.Single(g => g.Key == "infrastructure").Schemas.Select(s => s.Schema.Name),
                Is.EquivalentTo(new[] { "custom_extension", "public" }));
            Assert.That(groups.Sum(g => g.Schemas.Count), Is.EqualTo(4));
        }
        finally { foreach (var context in contexts) context.Dispose(); }
    }

    [Test]
    public async Task Documentation_nests_database_reference_and_renders_only_current_schemas_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDatabaseSchemaQuery>();
            services.AddSingleton<IDatabaseSchemaQuery>(new StubSchemaQuery());
        }));
        using var client = app.CreateClient();
        var hub = await client.GetStringAsync("/documentation");
        Assert.That(hub, Does.Contain("href=\"/documentation/database\""));
        var html = await client.GetStringAsync("/documentation/database");
        Assert.That(html, Does.Contain("DERP Company Database").And.Contain("Platform schemas")
            .And.Contain("Business schemas").And.Contain("Cross-module read models")
            .And.Contain("<code>IAM</code>").And.Contain("<code>stock</code>")
            .And.Contain("0 tables").And.Contain("No schemas in this category exist")
            .And.Contain("/documentation/database/erd/tables?q=stock.")
            .And.Contain("href=\"/documentation/database/erd\"")
            .And.Not.Contain("<code>reporting</code>").And.Not.Contain("<code>jobs</code>"));
        Assert.That(await client.GetStringAsync("/documentation/database/erd"),
            Does.Contain("href=\"/documentation/database\""));
    }

    [Test]
    public async Task Unavailable_catalog_does_not_claim_an_empty_database_or_expose_connection_errors()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDatabaseSchemaQuery>();
            services.AddSingleton<IDatabaseSchemaQuery>(new StubSchemaQuery(unavailable: true));
        }));
        using var client = app.CreateClient();
        var html = await client.GetStringAsync("/documentation/database");
        Assert.That(html, Does.Contain("schema catalog is unavailable").And.Contain("No schema inventory is shown")
            .And.Contain("/documentation/database/erd").And.Not.Contain("private connection error")
            .And.Not.Contain("0 schemas"));
    }

    [TestCase("/documentation/erd")]
    [TestCase("/documentation/erd/DERP.Customers")]
    [TestCase("/documentation/erd/tables")]
    [TestCase("/documentation/erd/tables/customers.customers")]
    public async Task Existing_erd_bookmarks_remain_readable_with_new_canonical_links(string path)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("/documentation/database/erd"));
    }

    [Test]
    public async Task PostgreSQL_catalog_query_reads_names_and_counts_without_application_tables()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection)
            { Database = "postgres" };
        await using var source = NpgsqlDataSource.Create(connection.ConnectionString);
        var schemas = await new DatabaseSchemaQuery(source).Read(CancellationToken.None);
        Assert.That(schemas.Select(s => s.Name), Does.Contain("public").And.Not.Contain("pg_catalog")
            .And.Not.Contain("information_schema"));
        Assert.That(schemas.All(s => !s.Name.StartsWith("pg_", StringComparison.Ordinal)
            && s.Tables >= 0 && s.Views >= 0), Is.True);
    }

    private sealed class StubSchemaQuery(bool unavailable = false) : IDatabaseSchemaQuery
    {
        public Task<IReadOnlyList<DatabaseSchema>> Read(CancellationToken ct) => unavailable
            ? throw new NpgsqlException("private connection error")
            : Task.FromResult<IReadOnlyList<DatabaseSchema>>([
                new("IAM", 2, 0), new("stock", 3, 1), new("public", 0, 0)
            ]);
    }
}
