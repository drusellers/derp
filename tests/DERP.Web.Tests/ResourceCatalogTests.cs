using System.Text.Json;
using DERP.Abstractions.Resources;
using DERP.Data;
using DERP.Web.Api;
using DERP.Web.Pages.Setup;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DERP.Web.Tests;

public sealed class ResourceCatalogTests
{
    private static ApiBusinessResourceCatalog Catalog() => ResourceCatalog.Compose(
        ResourceCatalogDefinitions.Resources, ResourceCatalogDefinitions.Projections, ResourceCatalogSurfaces.All);

    [Test]
    public void Inventory_is_valid_sorted_and_separates_business_meaning_from_maintenance()
    {
        var catalog = Catalog();
        var resources = catalog.Resources.ToDictionary(r => r.Id);
        Assert.Multiple(() =>
        {
            Assert.That(catalog.Resources.Count, Is.GreaterThan(45));
            Assert.That(catalog.Resources.Select(r => r.Id), Is.Ordered.Using<string>(StringComparer.Ordinal));
            Assert.That(catalog.Projections.Select(p => p.Id), Is.Ordered.Using<string>(StringComparer.Ordinal));
            Assert.That(resources["gl.accounts"].DataClass, Is.EqualTo(DataClass.Master));
            Assert.That(resources["payment-terms.definitions"].DataClass, Is.EqualTo(DataClass.Configuration));
            Assert.That(resources["sales.orders"].DataClass, Is.EqualTo(DataClass.Transaction));
            Assert.That(resources["functional-design.evidence"].DataClass, Is.EqualTo(DataClass.Transaction));
            Assert.That(resources["gl.period-history"].DataClass, Is.EqualTo(DataClass.Transaction));
            Assert.That(resources["warehouse.allocations"].DataClass, Is.EqualTo(DataClass.Transaction));
            Assert.That(resources["purchasing.supplier-items"].DataClass, Is.EqualTo(DataClass.Master));
            Assert.That(resources["iam.users"].Surfaces, Is.Empty);
            Assert.That(catalog.Projections.Single(p => p.Id == "planning.shortages").DerivedFrom, Does.Contain("stock.movements"));
        });
    }

    [TestCase(DataClass.Configuration, "configuration")]
    [TestCase(DataClass.Master, "master")]
    [TestCase(DataClass.Transaction, "transaction")]
    public void Classification_serializes_as_explicit_strings_without_global_enum_changes(DataClass value, string expected)
    {
        Assert.That(JsonSerializer.Serialize(value), Is.EqualTo("\"" + expected + "\""));
        Assert.That(JsonSerializer.Deserialize<DataClass>(JsonSerializer.Serialize(expected)), Is.EqualTo(value));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataClass>("0"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataClass>("\"reference\""));
        Assert.That(JsonSerializer.Serialize(DayOfWeek.Monday), Is.EqualTo("1"));
    }

    private static BusinessResourceDefinition Definition(string id = "test.resource") =>
        new(id, "DERP.Test", "Test", "Test resource", DataClass.Master, "UUID", [], "No new writes.");

    [Test]
    public void Rejects_duplicate_unknown_invalid_and_cyclic_definitions()
    {
        var resource = Definition();
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource, resource], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource with { DataClass = (DataClass)42 }], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource with { Id = "not a stable id" }], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource with { RelatedResources = ["unknown"] }], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource with { ParentResource = "unknown" }], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([
            resource with { ParentResource = "test.child" }, Definition("test.child") with { ParentResource = resource.Id }
        ], [], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [new("test.projection", "Test", ["unknown"], "Advisory")], []));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [new(resource.Id, "Test", [resource.Id], "Advisory")], []));
    }

    [Test]
    public void Rejects_conflicting_or_misleading_surface_declarations()
    {
        var resource = Definition();
        var surface = new ResourceSurface("inspect", "http", "read", "local-development", "/api/test", "No new behavior.", "GET");
        var binding = new ResourceSurfaceBinding([resource.Id], surface);
        void Reject(ResourceSurfaceBinding value) => Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [], [value]));
        Reject(binding with { ResourceIds = ["unknown"] });
        Reject(binding with { Surface = surface with { Effect = "write" } });
        Reject(binding with { Surface = surface with { Effect = "maybe" } });
        Reject(binding with { Surface = surface with { Channel = "filesystem" } });
        Reject(binding with { Surface = surface with { AccessContext = "public-admin" } });
        Reject(binding with { Surface = surface with { RelatedResources = ["unknown"] } });
        Reject(binding with { Surface = surface with { Channel = "ui", Effect = "write", HttpMethod = null } });
        Reject(binding with { ProjectionId = "unknown" });
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [], [binding, binding]));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [], [binding, binding with { Surface = surface with { ActionId = "other" } }]));
        Assert.Throws<InvalidOperationException>(() => ResourceCatalog.Compose([resource], [new("test.projection", "Test", [resource.Id], "Advisory")],
            [new([], surface with { HttpMethod = "POST", Effect = "write" }, "test.projection")]));
    }

    [Test]
    public void Snapshots_are_immutable_and_do_not_retain_mutable_source_collections()
    {
        string[] related = ["test.other"];
        string[] fields = ["name"];
        var first = Definition() with { RelatedResources = related };
        var binding = new ResourceSurfaceBinding([first.Id], new("load", "data-loader", "write", "trusted-local-admin", "data-load run", "Explicit admin operation.", Fields: fields));
        var catalog = ResourceCatalog.Compose([first, Definition("test.other")], [], [binding]);
        related[0] = "unknown"; fields[0] = "secret";
        var snapshot = catalog.Resources.Single(r => r.Id == first.Id);
        Assert.That(snapshot.RelatedResources, Is.EqualTo(new[] { "test.other" }));
        Assert.That(snapshot.Surfaces.Single().Fields, Is.EqualTo(new[] { "name" }));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)snapshot.RelatedResources)[0] = "unknown");
        Assert.Throws<NotSupportedException>(() => ((IList<BusinessResourceDefinition>)catalog.Resources).Clear());
    }

    [Test]
    public void All_owner_controlled_tables_are_classified_or_narrowly_excluded_without_a_database()
    {
        // Reuse the existing design-time enumeration, including its exclusion of cross-module key-only mappings.
        var tables = ErdCatalog.Current.Tables.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Add<DERP.PaymentTerms.PaymentTermsDbContext>(o => new(o));
        Add<DERP.EdiIntegration.EdiDbContext>(o => new(o));
        Add<DERP.IAM.IamDbContext>(o => new(o));
        Add<DERP.Onboarding.OnboardingDbContext>(o => new(o));
        Add<DERP.UI.UiDbContext>(o => new(o));
        var owners = ResourceCatalogDefinitions.StorageOwners;
        var exclusions = ResourceCatalogDefinitions.StorageExclusions;
        var ids = ResourceCatalogDefinitions.Resources.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Multiple(() =>
        {
            Assert.That(tables.Except(owners.Keys).Except(exclusions.Keys), Is.Empty, "Unclassified business storage");
            Assert.That(owners.Keys.Concat(exclusions.Keys).Except(tables), Is.Empty, "Stale storage declarations");
            Assert.That(owners.Keys.Intersect(exclusions.Keys), Is.Empty);
            Assert.That(owners.Values.All(ids.Contains), Is.True);
            Assert.That(exclusions.Values.All(v => v.Length > 20), Is.True);
        });
        void Add<T>(Func<DbContextOptions<T>, T> create) where T : DbContext
        {
            using var context = create(new DbContextOptionsBuilder<T>().UseDerpDatabase(new DerpDataOptions
                { ConnectionString = "Host=localhost;Port=1;Database=metadata_only;Timeout=1" }).Options);
            foreach (var table in context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables.Where(t => !t.IsExcludedFromMigrations))
                tables.Add(table.Schema + "." + table.Name);
        }
    }

    [Test]
    public async Task Advertised_CLI_paths_resolve_through_help_without_running_handlers()
    {
        var surfaces = ResourceCatalogSurfaces.All.Where(b => b.Surface.Channel is "cli" or "data-loader");
        foreach (var invocation in surfaces.Select(b => b.Surface.Invocation).Distinct(StringComparer.Ordinal))
        {
            using var output = new StringWriter(); using var error = new StringWriter();
            var cli = new DERP.CLI.CliApp(new StringReader(""), output, error);
            var exit = await cli.RunAsync(invocation.Split(' ').Append("--help").ToArray());
            Assert.That(exit, Is.Zero, invocation + ": " + error);
            Assert.That(error.ToString(), Is.Empty, invocation);
            Assert.That(output.ToString(), Does.Contain("Usage:"), invocation);
        }
    }

    [Test]
    public async Task Loader_fields_match_current_version_one_schemas_and_example_contract()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var schemas = Path.Combine(root!.FullName, "test-data", "schemas", "v1");
        var files = new Dictionary<string, string>
        {
            ["customers.customers"] = "customers", ["vendors.vendors"] = "vendors", ["inventory.items"] = "items",
            ["warehouse.warehouses"] = "warehouses", ["warehouse.bins"] = "warehouses", ["gl.accounts"] = "accounts",
            ["purchasing.supplier-items"] = "supplier-items", ["sales.posting-settings"] = "posting-accounts",
            ["purchasing.posting-settings"] = "posting-accounts", ["purchasing.invoice-charge-settings"] = "posting-accounts",
            ["receivables.financial-settings"] = "customers", ["payables.financial-settings"] = "vendors"
        };
        foreach (var resource in Catalog().Resources)
        {
            foreach (var surface in resource.Surfaces.Where(s => s.Channel == "data-loader" && s.ActionId == "run"))
            {
                using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(schemas, files[resource.Id] + ".schema.json")));
                var schema = document.RootElement;
                if (files[resource.Id] != "posting-accounts") schema = schema.GetProperty("properties").GetProperty("items").GetProperty("items");
                foreach (var field in surface.Fields!)
                {
                    var cursor = schema;
                    foreach (var part in field.Split('.'))
                    {
                        var array = part.EndsWith("[]", StringComparison.Ordinal);
                        var property = array ? part[..^2] : part;
                        Assert.That(cursor.GetProperty("properties").TryGetProperty(property, out var next), Is.True, resource.Id + ": " + field);
                        cursor = array ? next.GetProperty("items") : next;
                    }
                }
            }
        }
        var dataset = await new DERP.DataLoader.DataDirectoryReader().ReadAsync(Path.Combine(root.FullName, "test-data", "test-companies", "v23", "data"));
        Assert.That(dataset.Items, Is.Not.Empty);
        Assert.That(dataset.PostingAccounts, Is.Not.Empty);
    }

    [Test]
    public void Non_table_setup_and_scoped_policy_are_explicit_not_inferred_from_configuration_storage()
    {
        var resources = Catalog().Resources.ToDictionary(r => r.Id);
        foreach (var id in new[] { "sales.posting-settings", "sales.tax-settings", "sales.freight-settings", "sales.ship-via",
                     "purchasing.posting-settings", "purchasing.invoice-charge-settings", "email.settings", "llm.connections",
                     "functional-design.definitions", "onboarding.definitions" })
            Assert.That(resources[id].DataClass, Is.EqualTo(DataClass.Configuration), id);
        Assert.That(DERP.FunctionalDesign.DesignCatalog.All, Is.Not.Empty);
        Assert.That(resources["functional-design.definitions"].Surfaces.Any(s => s.Invocation == "fdd definitions"), Is.True);
        Assert.That(resources["sales.posting-settings"].Surfaces.Where(s => s.Channel == "data-loader").All(s => s.Fields!.All(f => f.StartsWith("orderToCash.", StringComparison.Ordinal))), Is.True);
        Assert.That(resources["configuration.entries"].Surfaces.Any(s => s.Channel == "data-loader"), Is.False);
    }

    [Test]
    public void Loader_metadata_is_field_scoped_and_does_not_promise_new_adapters()
    {
        var resources = Catalog().Resources.ToDictionary(r => r.Id);
        var loaders = resources.Values.SelectMany(r => r.Surfaces).Where(s => s.Channel == "data-loader").ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(loaders.All(s => s.Format == "json" && s.FormatVersion == "1" && s.Fields is { Count: > 0 }), Is.True);
            Assert.That(loaders.All(s => s.AccessContext == "trusted-local-admin"), Is.True);
            Assert.That(loaders.Where(s => s.ActionId == "run").All(s => s.Effect == "write"), Is.True);
            Assert.That(loaders.Where(s => s.ActionId != "run").All(s => s.Effect == "read"), Is.True);
            Assert.That(resources["inventory.measurements"].Surfaces.Any(s => s.Channel == "data-loader"), Is.False);
            Assert.That(resources["payment-terms.definitions"].Surfaces.Any(s => s.Channel == "data-loader"), Is.False);
            Assert.That(resources["sales.orders"].Surfaces.Any(s => s.Channel == "data-loader"), Is.False);
            Assert.That(resources["warehouse.bins"].Surfaces.Where(s => s.Channel == "data-loader").All(s => s.Fields!.Contains("defaultBin")), Is.True);
            Assert.That(ResourceCatalogSurfaces.All.Any(s => s.Surface.Format is "parquet" or "yaml"), Is.False);
        });
    }
}
