using System.Globalization;
using System.Text.Json;
using DERP.Customers;
using DERP.Migrations;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI.Tests;

public sealed class MasterParsingTests
{
    [TestCase("customer")]
    [TestCase("vendor")]
    [TestCase("item")]
    [TestCase("warehouse")]
    public async Task Help_does_not_need_connection(string group)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync([group, "--help"]);
        Assert.That(code, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("create").And.Contain("update"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public async Task Customer_search_help_describes_options_without_a_connection()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(["customer", "search", "--help"]);
        Assert.That(code, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain("text").And.Contain("--limit").And.Contain("--offset").And.Contain("--inactive"));
    }

    [TestCase("list")]
    [TestCase("add")]
    [TestCase("update")]
    [TestCase("remove")]
    public async Task Item_measurement_help_needs_no_connection(string verb)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(["item", "measurements", verb, "--help"]);
        Assert.That(code, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Contain("number"));
        if (verb is "update" or "remove") Assert.That(output.ToString(), Does.Contain("--version"));
        if (verb is "add" or "update") Assert.That(output.ToString(), Does.Contain("--dimension-unit").And.Contain("--weight-unit"));
    }

    [TestCase("customer", "search")]
    [TestCase("item", "deactivate", "WIDGET")]
    [TestCase("customer", "delete", "ACME")]
    [TestCase("warehouse", "create")]
    [TestCase("item", "update", "WIDGET", "--stocking-unit", "KG")]
    public async Task Unsupported_or_incomplete_commands_are_usage_errors(params string[] args)
    {
        var code = await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(args);
        Assert.That(code, Is.EqualTo(1));
    }
}

[TestFixture]
[NonParallelizable]
public sealed class MasterPostgresTests
{
    private static string ConnectionString => DERP.Data.PostgresApplicationName.Apply(
        Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Database=derp_cli_test;Username=derp;Password=derp", "derp/tests");
    private ServiceProvider services = null!;

    [SetUp]
    public async Task SetUp()
    {
        var collection = new ServiceCollection();
        collection.AddDerpCustomers(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        collection.AddDerpVendors(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        collection.AddDerpInventory(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        collection.AddDerpWarehouse(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        await db.Database.EnsureDeletedAsync();
        await using var system = new SystemDbContext(ModuleContexts.Options<SystemDbContext>(SystemDbContext.Schema,
            new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false }.ConnectionString));
        await system.Database.MigrateAsync();
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        foreach (var context in new DbContext[]
        {
            scope.ServiceProvider.GetRequiredService<VendorsDbContext>(),
            scope.ServiceProvider.GetRequiredService<InventoryDbContext>(),
            scope.ServiceProvider.GetRequiredService<WarehouseDbContext>()
        })
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    private sealed class MasterServiceAuthorizer : DERP.Abstractions.IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    [Test]
    public async Task Shared_customer_service_preserves_omission_clears_explicit_null_and_fences_stale_or_invalid_updates()
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        var operations = new CustomerMasterOperations(db, new MasterServiceAuthorizer());
        var row = await operations.Create(new(Guid.NewGuid(), "Shared customer", "APP-01", "Contact", "contact@example.com", "123"));
        var originalVersion = row.Version;
        await operations.Update(new(row.Id, originalVersion, ContactName: new(true, null)));
        var updated = await operations.Get(row.Id);
        Assert.That(updated!.ContactName, Is.Null);
        Assert.That(updated.Email, Is.EqualTo("contact@example.com"));
        Assert.That(updated.Phone, Is.EqualTo("123"));
        Assert.That(updated.Version, Is.Not.EqualTo(originalVersion));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () => await operations.Update(new(row.Id, originalVersion, Name: new(true, "Stale"))));
        Assert.ThrowsAsync<ArgumentException>(async () => await operations.Update(new(row.Id, updated.Version,
            Name: new(true, "Must not leak"), Email: new(true, new string('x', 321)))));
        Assert.That(db.ChangeTracker.HasChanges(), Is.False);
        Assert.That((await operations.Get(row.Id))!.Name, Is.EqualTo("Shared customer"));
    }

    [TestCase("customer", "number")]
    [TestCase("vendor", "number")]
    [TestCase("item", "number")]
    [TestCase("warehouse", "code")]
    public async Task Create_lookup_rename_renumber_and_page(string group, string key)
    {
        var generated = await Ok(group, "create", "--name", " Generated ");
        Assert.That(generated.GetProperty(key).GetString(), Is.EqualTo("000001"));
        Assert.That(generated.GetProperty("createdBy").GetString(), Is.EqualTo("master-tester"));
        var created = await Ok(group, "create", "--" + key, " example-01 ", "--name", "Example [master]");
        Assert.That(created.GetProperty(key).GetString(), Is.EqualTo("EXAMPLE-01"));
        var shown = await Ok(group, "show", " example-01 ");
        Assert.That(shown.GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
        var updated = await Ok(group, "update", "example-01", "--" + key, "new-key", "--name", " New name ");
        Assert.Multiple(() =>
        {
            Assert.That(updated.GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
            Assert.That(updated.GetProperty("name").GetString(), Is.EqualTo("New name"));
            Assert.That(updated.GetProperty("modifiedBy").GetString(), Is.EqualTo("master-tester"));
            Assert.That(updated.GetProperty("version").GetGuid(), Is.Not.EqualTo(created.GetProperty("version").GetGuid()));
        });
        Assert.That((await Run(group, "show", "example-01")).Code, Is.EqualTo(3));
        Assert.That((await Ok(group, "list", "--limit", "1")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok(group, "list", "--offset", "2")).GetArrayLength(), Is.Zero);
        var human = await Run(group, "show", "000001", "--json", "false");
        Assert.That(human.Code, Is.Zero, human.Error);
        Assert.That(human.Output, Does.Contain("Generated"));
    }

    [TestCase("customer")]
    [TestCase("vendor")]
    [TestCase("warehouse")]
    public async Task Inactive_records_are_retained_and_can_be_reactivated(string group)
    {
        var created = await Ok(group, "create", "--name", "Retained");
        var key = created.GetProperty(group == "warehouse" ? "code" : "number").GetString()!;
        await Ok(group, "deactivate", key);
        Assert.That((await Ok(group, "list")).GetArrayLength(), Is.Zero);
        Assert.That((await Ok(group, "list", "--inactive")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok(group, "show", key)).GetProperty("isActive").GetBoolean(), Is.False);
        await Ok(group, "activate", key);
        Assert.That((await Ok(group, "list")).GetArrayLength(), Is.EqualTo(1));
    }

    [TestCase("customer")]
    [TestCase("vendor")]
    public async Task Partial_contact_updates_preserve_omitted_fields_and_empty_clears(string group)
    {
        await Ok(group, "create", "--number", "contact", "--name", "Contact", "--contact-name", " Alice ",
            "--email", " alice@example.com ", "--phone", "123");
        var updated = await Ok(group, "update", "contact", "--email", "new@example.com");
        Assert.That(updated.GetProperty("contactName").GetString(), Is.EqualTo("Alice"));
        Assert.That(updated.GetProperty("phone").GetString(), Is.EqualTo("123"));
        var cleared = await Ok(group, "update", "contact", "--phone", "");
        Assert.That(cleared.GetProperty("phone").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(cleared.GetProperty("email").GetString(), Is.EqualTo("new@example.com"));
        Assert.That((await Run(group, "update", "contact", "--name", "Not saved", "--email", new string('x', 321))).Code, Is.EqualTo(2));
        Assert.That((await Ok(group, "show", "contact")).GetProperty("name").GetString(), Is.EqualTo("Contact"));
    }

    [Test]
    public async Task Item_price_description_and_immutable_stocking_unit()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var created = await Ok("item", "create", "--number", "widget", "--name", "Widget", "--standard-price", "12.3456",
                "--description", " Packaged widget ", "--stocking-unit", " kg ");
            Assert.That(created.GetProperty("standardPrice").GetDecimal(), Is.EqualTo(12.3456m));
            Assert.That(created.GetProperty("stockingUnit").GetString(), Is.EqualTo("KG"));
            var updated = await Ok("item", "update", "widget", "--standard-price", "15.0001");
            Assert.That(updated.GetProperty("description").GetString(), Is.EqualTo("Packaged widget"));
            Assert.That(updated.GetProperty("stockingUnit").GetString(), Is.EqualTo("KG"));
            Assert.That((await Ok("item", "update", "widget", "--description", "")).GetProperty("description").ValueKind, Is.EqualTo(JsonValueKind.Null));
            foreach (var invalid in new[] { "-1", "1.00001", "1000000000000000", "12,34" })
                Assert.That((await Run("item", "update", "widget", "--name", "Not saved", "--standard-price", invalid)).Code, Is.EqualTo(2));
            Assert.That((await Ok("item", "show", "widget")).GetProperty("name").GetString(), Is.EqualTo("Widget"));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [TestCase("customer", "number")]
    [TestCase("vendor", "number")]
    [TestCase("item", "number")]
    [TestCase("warehouse", "code")]
    public async Task Failures_are_structured_and_do_not_write(string group, string key)
    {
        Assert.That((await Run(group, "create", "--name", "No actor", "--actor", "")).Code, Is.EqualTo(2));
        Assert.That((await Run(group, "create", "--name", "Invalid", "--" + key, "bad/key")).Code, Is.EqualTo(2));
        Assert.That((await Ok(group, "list")).GetArrayLength(), Is.Zero);
        await Ok(group, "create", "--name", "Original", "--" + key, "unique");
        Assert.That((await Run(group, "show", "unique", "--actor", "")).Code, Is.Zero);
        var duplicate = await Run(group, "create", "--name", "Duplicate", "--" + key, "UNIQUE");
        Assert.That(duplicate.Code, Is.EqualTo(5));
        Assert.That(duplicate.Output, Is.Empty);
        Assert.That(JsonDocument.Parse(duplicate.Error).RootElement.GetProperty("code").GetInt32(), Is.EqualTo(5));
        Assert.That((await Run(group, "update", "unique")).Code, Is.EqualTo(2));
        Assert.That((await Run(group, "list", "--limit", "0")).Code, Is.EqualTo(2));
        Assert.That((await Run(group, "list", "--offset", "-1")).Code, Is.EqualTo(2));
        Assert.That((await Run(group, "show", "missing")).Code, Is.EqualTo(3));
        Assert.That((await Ok(group, "list")).GetArrayLength(), Is.EqualTo(1));
        await Ok(group, "create", "--name", "Other", "--" + key, "other");
        Assert.That((await Run(group, "update", "other", "--" + key, "unique", "--name", "Not saved")).Code, Is.EqualTo(5));
        Assert.That((await Ok(group, "show", "other")).GetProperty("name").GetString(), Is.EqualTo("Other"));
    }

    [TestCase("acme")]
    [TestCase("copper")]
    [TestCase("alice")]
    [TestCase("quartz")]
    [TestCase("0198")]
    public async Task Customer_search_matches_fields_and_returns_score_without_an_actor(string text)
    {
        var created = await Ok("customer", "create", "--number", "ACME-001", "--name", "Copper Works",
            "--contact-name", "Alice", "--email", "billing@quartz.example", "--phone", "+1 555 0198");
        var hits = await Ok("customer", "search", text, "--actor", "");
        Assert.That(hits.GetArrayLength(), Is.EqualTo(1));
        Assert.That(hits[0].GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
        Assert.That(hits[0].GetProperty("score").GetSingle(), Is.GreaterThan(0));
        Assert.That(hits[0].GetProperty("email").GetString(), Is.EqualTo("billing@quartz.example"));
        var human = await Run("customer", "search", text, "--json", "false");
        Assert.That(human.Code, Is.Zero, human.Error);
        Assert.That(human.Output, Does.Contain("Copper").And.Contain("Works").And.Contain("score"));
        Assert.That((await Ok("customer", "search", "absenttoken")).GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task Customer_search_ranks_pages_and_includes_inactive_only_when_requested()
    {
        await Ok("customer", "create", "--number", "STRONG", "--name", "copper copper copper");
        await Ok("customer", "create", "--number", "WEAK", "--name", "copper silver bronze iron zinc");
        await Ok("customer", "create", "--number", "INACTIVE", "--name", "copper");
        await Ok("customer", "deactivate", "INACTIVE");
        var all = await Ok("customer", "search", "copper");
        Assert.That(all.GetArrayLength(), Is.EqualTo(2));
        Assert.That(all[0].GetProperty("number").GetString(), Is.EqualTo("STRONG"));
        Assert.That(all[0].GetProperty("score").GetSingle(), Is.GreaterThan(all[1].GetProperty("score").GetSingle()));
        var page = await Ok("customer", "search", "copper", "--limit", "1", "--offset", "1");
        Assert.That(page.GetArrayLength(), Is.EqualTo(1));
        Assert.That(page[0].GetProperty("id").GetGuid(), Is.EqualTo(all[1].GetProperty("id").GetGuid()));
        Assert.That((await Ok("customer", "search", "copper", "--inactive")).GetArrayLength(), Is.EqualTo(3));
        Assert.That((await Ok("customer", "search", "copper", "--offset", "10")).GetArrayLength(), Is.Zero);
    }

    [TestCase("customer", "search", " ")]
    [TestCase("customer", "search", "test", "--limit", "0")]
    [TestCase("customer", "search", "test", "--limit", "1001")]
    [TestCase("customer", "search", "test", "--offset", "-1")]
    public async Task Invalid_customer_search_returns_structured_input_error(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.EqualTo(2));
        Assert.That(result.Output, Is.Empty);
        Assert.That(JsonDocument.Parse(result.Error).RootElement.GetProperty("code").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task Item_packaged_measurements_round_trip_with_audit_and_versioned_updates_and_removal()
    {
        var item = await Ok("item", "create", "--number", "PACK", "--name", "Packaged item", "--stocking-unit", "EA");
        Assert.That((await Ok("item", "measurements", "list", "pack", "--actor", "")).GetArrayLength(), Is.Zero);
        var originalCulture = CultureInfo.CurrentCulture;
        JsonElement profile;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            profile = await Ok(PackageArgs("add", "pack", "--quantity", "12.5"));
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
        var id = profile.GetProperty("id").GetGuid().ToString();
        var version = profile.GetProperty("version").GetGuid().ToString();
        Assert.Multiple(() =>
        {
            Assert.That(profile.GetProperty("quantity").GetDecimal(), Is.EqualTo(12.5m));
            Assert.That(profile.GetProperty("boundingVolume").GetDecimal(), Is.EqualTo(1920000m));
            Assert.That(profile.GetProperty("dimensionUnit").GetString(), Is.EqualTo("Millimeter"));
            Assert.That(profile.GetProperty("weightUnit").GetString(), Is.EqualTo("Gram"));
            Assert.That(profile.GetProperty("createdBy").GetString(), Is.EqualTo("master-tester"));
        });
        var updated = await Ok(PackageArgs("update", "pack", id, "--version", version, "--height", "100.1234"));
        Assert.That(updated.GetProperty("quantity").GetDecimal(), Is.EqualTo(12.5m));
        Assert.That(updated.GetProperty("height").GetDecimal(), Is.EqualTo(100.1234m));
        Assert.That(updated.GetProperty("modifiedBy").GetString(), Is.EqualTo("master-tester"));
        Assert.That(updated.GetProperty("version").GetGuid().ToString(), Is.Not.EqualTo(version));
        Assert.That((await Run(PackageArgs("update", "pack", id, "--version", version))).Code, Is.EqualTo(4));
        Assert.That((await Run("item", "measurements", "remove", "pack", id, "--version", version)).Code, Is.EqualTo(4));
        var unchangedItem = await Ok("item", "show", "pack");
        Assert.That(unchangedItem.GetProperty("stockingUnit").GetString(), Is.EqualTo("EA"));
        Assert.That(unchangedItem.GetProperty("version").GetGuid(), Is.EqualTo(item.GetProperty("version").GetGuid()));
        Assert.That(unchangedItem.GetProperty("measurementProfiles").GetArrayLength(), Is.EqualTo(1));
        await Ok("item", "measurements", "remove", "pack", id, "--version", updated.GetProperty("version").GetGuid().ToString());
        Assert.That((await Ok("item", "measurements", "list", "pack")).GetArrayLength(), Is.Zero);
        Assert.That((await Ok("item", "show", "pack")).GetProperty("id").GetGuid(), Is.EqualTo(item.GetProperty("id").GetGuid()));
    }

    [Test]
    public async Task Item_measurements_reject_invalid_sets_scope_changes_duplicates_and_foreign_profiles()
    {
        await Ok("item", "create", "--number", "PACK", "--name", "Package");
        await Ok("item", "create", "--number", "OTHER", "--name", "Other item");
        foreach (var (option, value) in new[] { ("--quantity", "0"), ("--quantity", "1.00001"),
            ("--height", "-1"), ("--width", "0"), ("--length", "1000000"), ("--weight", "1.00001"),
            ("--dimension-unit", "99"), ("--weight-unit", "Stone"), ("--height", "12,3") })
            Assert.That((await Run(PackageArgs("add", "pack", "--quantity", "12", option, value))).Code, Is.EqualTo(2), option + "=" + value);
        Assert.That((await Ok("item", "measurements", "list", "pack")).GetArrayLength(), Is.Zero);
        var profile = await Ok(PackageArgs("add", "pack", "--quantity", "12"));
        Assert.That((await Run(PackageArgs("add", "pack", "--quantity", "12"))).Code, Is.EqualTo(2));
        var id = profile.GetProperty("id").GetGuid().ToString();
        var version = profile.GetProperty("version").GetGuid().ToString();
        Assert.That((await Run(PackageArgs("update", "other", id, "--version", version))).Code, Is.EqualTo(3));
        Assert.That((await Run("item", "measurements", "remove", "other", id, "--version", version)).Code, Is.EqualTo(3));
        Assert.That((await Run(PackageArgs("update", "pack", id, "--version", version, "--weight-unit", "99"))).Code, Is.EqualTo(2));
        Assert.That((await Run(PackageArgs("update", "pack", id, "--version", version, "--quantity", "24"))).Code, Is.EqualTo(1));
        Assert.That((await Run(PackageArgs("update", "pack", id))).Code, Is.EqualTo(1));
        var retained = (await Ok("item", "measurements", "list", "pack"))[0];
        Assert.That(retained.GetProperty("version").GetGuid().ToString(), Is.EqualTo(version));
        Assert.That(retained.GetProperty("height").GetDecimal(), Is.EqualTo(120m));
    }

    private static string[] PackageArgs(string verb, string number, params string[] extra)
    {
        // Overrides replace defaults so each option appears exactly once.
        var values = new Dictionary<string, string> { ["--height"] = "120", ["--width"] = "80", ["--length"] = "200",
            ["--dimension-unit"] = "millimeter", ["--weight"] = "450", ["--weight-unit"] = "gram" };
        var args = new List<string> { "item", "measurements", verb, number };
        for (var i = 0; i < extra.Length; i++)
        {
            if (extra[i].StartsWith("--")) values[extra[i]] = extra[++i];
            else args.Add(extra[i]);
        }
        foreach (var pair in values) args.AddRange([pair.Key, pair.Value]);
        return args.ToArray();
    }

    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(result.Error, Is.Empty);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }

    private async Task<(int Code, string Output, string Error)> Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var options = new List<string> { "--connection", ConnectionString, "--json" };
        if (!args.Contains("--actor")) options.AddRange(["--actor", "master-tester"]);
        options.AddRange(args);
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
