using System.Text.Json;
using DERP.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI.Tests;

public sealed class ConfigurationParsingTests
{
    [TestCase("config", "--help")]
    [TestCase("config", "set", "--help")]
    public async Task Help_needs_no_database(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(args);
        Assert.That(code, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase("config", "get")]
    [TestCase("config", "set")]
    [TestCase("config", "unset")]
    [TestCase("config", "delete", "key")]
    public async Task Invalid_commands_are_usage_errors(params string[] args)
    {
        var code = await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(args);
        Assert.That(code, Is.EqualTo(1));
    }
}

[TestFixture]
[NonParallelizable]
public sealed class ConfigurationCommandPostgresTests
{
    private static string ConnectionString => DERP.Data.PostgresApplicationName.Apply(
        Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Database=derp_cli_test;Username=derp;Password=derp", "derp/tests");
    private ServiceProvider services = null!;

    [SetUp]
    public async Task SetUp()
    {
        var collection = new ServiceCollection();
        collection.AddDerpConfiguration(o => { o.ConnectionString = ConnectionString; o.EnableRetryOnFailure = false; });
        services = collection.BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown() => await services.DisposeAsync();

    [Test]
    public async Task Set_get_replace_and_list_use_shared_store_and_auditing()
    {
        var created = await Ok("config", "set", " FeatureFlags:NewPosting ", "--value", "secret-value",
            "--content-type", " application/json ", "--description", "Experimental");
        Assert.That(created.TryGetProperty("value", out _), Is.False);
        Assert.That(created.GetProperty("contentType").GetString(), Is.EqualTo("application/json"));
        var shown = await Ok("config", "get", "featureflags:newposting", "--actor", "");
        Assert.That(shown.GetProperty("value").GetString(), Is.EqualTo("secret-value"));
        Assert.That(shown.GetProperty("createdBy").GetString(), Is.EqualTo("config-tester"));
        var updated = await Ok("config", "set", "FEATUREFLAGS:NEWPOSTING", "--value", "replacement");
        Assert.That(updated.GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
        Assert.That(updated.GetProperty("version").GetGuid(), Is.Not.EqualTo(created.GetProperty("version").GetGuid()));
        Assert.That(updated.GetProperty("description").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(updated.GetProperty("contentType").GetString(), Is.EqualTo("text/plain"));
        Assert.That((await Ok("config", "get", "featureflags:newposting")).GetProperty("modifiedBy").GetString(), Is.EqualTo("config-tester"));
        var list = await Run(["config", "list", "--actor", ""]);
        Assert.That(list.Code, Is.Zero, list.Error);
        Assert.That(list.Output, Does.Not.Contain("replacement"));
        Assert.That(JsonDocument.Parse(list.Output).RootElement.GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public async Task Exact_scope_and_effective_database_resolution_match_provider()
    {
        await Ok("config", "set", "App:Mode", "--value", "global");
        await Ok("config", "--environment", " Development ", "set", "app:mode", "--value", "dev");
        Assert.That((await Ok("config", "get", "APP:MODE")).GetProperty("value").GetString(), Is.EqualTo("global"));
        Assert.That((await Ok("config", "get", "app:mode", "--environment", "Development")).GetProperty("value").GetString(), Is.EqualTo("dev"));
        Assert.That((await Run(["config", "get", "app:mode", "--environment", "Production"])).Code, Is.EqualTo(3));
        foreach (var environment in new[] { "Development", "development", "Production", "" })
        {
            var result = await Ok("config", "get", "app:mode", "--environment", environment, "--effective");
            var configuration = new ConfigurationBuilder().AddDerpDatabaseConfiguration(o =>
            {
                o.ConnectionString = ConnectionString;
                o.EnvironmentName = environment;
                o.ReloadOnChange = false;
                o.Optional = false;
            }).Build();
            using ((IDisposable)configuration)
                Assert.That(result.GetProperty("value").GetString(), Is.EqualTo(configuration["App:Mode"]));
        }
        Assert.That((await Ok("config", "list")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok("config", "list", "--environment", "Production")).GetArrayLength(), Is.Zero);
        Assert.That((await Ok("config", "get", "app:mode", "--environment", "Production", "--effective"))
            .GetProperty("environmentName").GetString(), Is.Empty);
    }

    [Test]
    public async Task Unset_is_scoped_soft_delete_and_set_restores_identity()
    {
        await Ok("config", "set", "App:Mode", "--value", "global");
        var created = await Ok("config", "set", "App:Mode", "--environment", "Test", "--value", "override");
        var removed = await Ok("config", "unset", "APP:MODE", "--environment", "Test");
        Assert.That(removed.GetProperty("isSet").GetBoolean(), Is.False);
        Assert.That((await Run(["config", "get", "App:Mode", "--environment", "Test"])).Code, Is.EqualTo(3));
        Assert.That((await Ok("config", "get", "App:Mode", "--environment", "Test", "--effective"))
            .GetProperty("value").GetString(), Is.EqualTo("global"));
        await Ok("config", "unset", "App:Mode", "--environment", "Test");
        await using (var scope = services.CreateAsyncScope())
        {
            var deleted = await scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries
                .IgnoreQueryFilters().SingleAsync(e => e.EnvironmentName == "Test");
            Assert.That(deleted.IsDeleted, Is.True);
            Assert.That(deleted.DeletedBy, Is.EqualTo("config-tester"));
        }
        var restored = await Ok("config", "set", "app:mode", "--environment", "Test", "--value", "restored");
        Assert.That(restored.GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
        Assert.That((await Ok("config", "list", "--environment", "Test")).GetArrayLength(), Is.EqualTo(1));
        await Ok("config", "unset", "App:Mode");
        await Ok("config", "unset", "App:Mode", "--environment", "Test");
        Assert.That((await Run(["config", "get", "App:Mode", "--effective"])).Code, Is.EqualTo(3));
    }

    [Test]
    public async Task Effective_get_ignores_inactive_values_but_exact_get_can_inspect_them()
    {
        await Ok("config", "set", "Key", "--value", "global");
        var created = await Ok("config", "set", "Key", "--environment", "Test", "--value", "inactive");
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>();
            var entry = await db.ConfigurationEntries.SingleAsync(e => e.EnvironmentName == "Test");
            entry.IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.That((await Ok("config", "get", "Key", "--environment", "Test")).GetProperty("isActive").GetBoolean(), Is.False);
        Assert.That((await Ok("config", "get", "Key", "--environment", "Test", "--effective")).GetProperty("value").GetString(), Is.EqualTo("global"));
        var restored = await Ok("config", "set", "Key", "--environment", "Test", "--value", "active");
        Assert.That(restored.GetProperty("id").GetGuid(), Is.EqualTo(created.GetProperty("id").GetGuid()));
        Assert.That(restored.GetProperty("isActive").GetBoolean(), Is.True);
    }

    [Test]
    public async Task Stdin_and_empty_values_preserve_exact_text_and_outputs_do_not_echo_values()
    {
        const string text = " sensitive [text]\nwith trailing whitespace \n";
        var result = await Run(["config", "set", "Text", "--stdin"], text);
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Not.Contain("sensitive"));
        Assert.That((await Ok("config", "get", "Text")).GetProperty("value").GetString(), Is.EqualTo(text));
        await Ok("config", "set", "Text", "--value", "");
        Assert.That((await Ok("config", "get", "Text")).GetProperty("value").GetString(), Is.Empty);
        await Ok("config", "set", "A", "--value", "a");
        var page = await Ok("config", "list", "--limit", "1", "--offset", "1");
        Assert.That(page.GetArrayLength(), Is.EqualTo(1));
        Assert.That(page[0].GetProperty("key").GetString(), Is.EqualTo("Text"));
        var human = await Run(["config", "get", "Text", "--json", "false"]);
        Assert.That(human.Code, Is.Zero, human.Error);
        Assert.That(human.Output, Does.Contain("text/plain"));
    }

    [Test]
    public async Task Invalid_inputs_and_missing_actor_fail_without_mutating_or_echoing_values()
    {
        var invalid = new[]
        {
            new[] { "config", "set", "Key" },
            new[] { "config", "set", "Key", "--value", "secret", "--stdin" },
            new[] { "config", "set", "Key", "--value", "secret", "--actor", "" },
            new[] { "config", "set", " ", "--value", "secret" },
            new[] { "config", "set", new string('x', 513), "--value", "secret" },
            new[] { "config", "set", "Key", "--value", "secret", "--environment", new string('x', 101) },
            new[] { "config", "set", "Key", "--value", "secret", "--content-type", " " },
            new[] { "config", "set", "Key", "--value", "secret", "--description", new string('x', 1001) },
            new[] { "config", "set", "Key", "--value", "secret", "--content-type", new string('x', 101) },
            new[] { "config", "list", "--limit", "0" },
            new[] { "config", "list", "--offset", "-1" },
            new[] { "config", "unset", "Key", "--actor", "" }
        };
        foreach (var args in invalid)
        {
            var result = await Run(args);
            Assert.That(result.Code, Is.EqualTo(2), string.Join(' ', args));
            Assert.That(result.Output, Is.Empty);
            Assert.That(result.Error, Does.Not.Contain("secret"));
            Assert.That(JsonDocument.Parse(result.Error).RootElement.GetProperty("code").GetInt32(), Is.EqualTo(2));
        }
        Assert.That((await Ok("config", "list")).GetArrayLength(), Is.Zero);
    }

    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Error);
        Assert.That(result.Error, Is.Empty);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }

    private async Task<(int Code, string Output, string Error)> Run(string[] args, string stdin = "")
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var options = new List<string> { "--connection", ConnectionString, "--json" };
        if (!args.Contains("--actor")) options.AddRange(["--actor", "config-tester"]);
        options.AddRange(args);
        var code = await new CliApp(new StringReader(stdin), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
