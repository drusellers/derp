using DERP.Configuration;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace DERP.Configuration.Tests;

[TestFixture]
[NonParallelizable]
public sealed class ConfigurationIntegrationTests
{
    private const string EnvironmentVariablePrefix = "DERP_CONFIGURATION_TEST_";

    [OneTimeSetUp]
    public async Task RequirePostgres()
    {
        var adminConnectionString = new NpgsqlConnectionStringBuilder(ConfigurationTestConnectionStrings.Default)
        {
            Database = "postgres",
        }.ConnectionString;

        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        Exception? lastException = null;

        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                await using var connection = new NpgsqlConnection(adminConnectionString);
                await connection.OpenAsync();
                return;
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                lastException = exception;
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        Assert.Fail($"PostgreSQL is not available. Start it with `docker compose up -d postgres`. Last error: {lastException?.Message}");
    }

    [SetUp]
    public async Task RecreateDatabase()
    {
        ClearEnvironmentVariables();

        await using var services = BuildConfigurationServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>();

        await context.Database.EnsureDeletedAsync();
        // EF's ParadeDB-configured data source and the configuration provider's
        // direct Npgsql connections have separate pools. Invalidate both after DROP.
        using var directConnection = new NpgsqlConnection(ConfigurationTestConnectionStrings.Default);
        NpgsqlConnection.ClearPool(directConnection);
        await context.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public void TearDown() => ClearEnvironmentVariables();

    [Test]
    public void Model_maps_configuration_entries_to_the_configuration_schema()
    {
        var options = new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseDerpDatabase(new DerpDataOptions
            {
                ConnectionString = ConfigurationTestConnectionStrings.Default,
                EnableRetryOnFailure = false,
            })
            .Options;

        using var context = new ConfigurationDbContext(options);
        var entityType = context.Model.FindEntityType(typeof(ConfigurationEntry));

        Assert.That(entityType, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(entityType!.GetSchema(), Is.EqualTo(ConfigurationDataDefaults.Schema));
            Assert.That(entityType.GetTableName(), Is.EqualTo("configuration_entries"));
            Assert.That(entityType.FindProperty(nameof(ConfigurationEntry.Key))!.GetMaxLength(), Is.EqualTo(ConfigurationDataDefaults.KeyMaxLength));
            Assert.That(entityType.FindProperty(nameof(ConfigurationEntry.Version))!.IsConcurrencyToken, Is.True);
            Assert.That(entityType.GetIndexes().Any(index => index.GetDatabaseName() == "ux_configuration_entries_key_environment"), Is.True);
            Assert.That(entityType.GetDeclaredQueryFilters().Any(filter => filter.Key == "DerpSoftDelete"), Is.True);
        });
    }

    [Test]
    public async Task Database_configuration_provider_respects_yaml_database_environment_and_cli_order()
    {
        await SeedAsync(
            new DerpConfigurationValue("Demo:DatabaseOverridesYaml", "from-db"),
            new DerpConfigurationValue("Demo:EnvironmentOverridesDatabase", "from-db"),
            new DerpConfigurationValue("Demo:CommandLineOverridesEnvironment", "from-db"),
            new DerpConfigurationValue("Demo:EnvironmentSpecific", "from-db-global"),
            new DerpConfigurationValue("Demo:EnvironmentSpecific", "from-db-development", "Development"));

        Environment.SetEnvironmentVariable($"{EnvironmentVariablePrefix}Demo__EnvironmentOverridesDatabase", "from-env");
        Environment.SetEnvironmentVariable($"{EnvironmentVariablePrefix}Demo__CommandLineOverridesEnvironment", "from-env");

        var configuration = BuildConfiguration(reloadOnChange: false, commandLineArguments: ["--Demo:CommandLineOverridesEnvironment=from-cli"]);
        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(configuration["Demo:YamlOnly"], Is.EqualTo("from-yaml"));
                Assert.That(configuration["Demo:DatabaseOverridesYaml"], Is.EqualTo("from-db"));
                Assert.That(configuration["Demo:EnvironmentOverridesDatabase"], Is.EqualTo("from-env"));
                Assert.That(configuration["Demo:CommandLineOverridesEnvironment"], Is.EqualTo("from-cli"));
                Assert.That(configuration["Demo:EnvironmentSpecific"], Is.EqualTo("from-db-development"));
            });
        }
        finally
        {
            (configuration as IDisposable)?.Dispose();
        }
    }

    [Test]
    public async Task Database_configuration_provider_reloads_and_updates_options_monitor_and_new_options_snapshots()
    {
        await SeedAsync(new DerpConfigurationValue("Hot:Message", "before"));

        var configuration = BuildConfiguration(reloadOnChange: true, reloadInterval: TimeSpan.FromMilliseconds(100));
        try
        {
            var services = new ServiceCollection();
            services.AddOptions();
            services.Configure<HotOptions>(configuration.GetSection("Hot"));

            await using var serviceProvider = services.BuildServiceProvider(validateScopes: true);
            using var initialScope = serviceProvider.CreateScope();

            Assert.That(initialScope.ServiceProvider.GetRequiredService<IOptionsSnapshot<HotOptions>>().Value.Message, Is.EqualTo("before"));

            var changed = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var monitor = serviceProvider.GetRequiredService<IOptionsMonitor<HotOptions>>();
            using var changeRegistration = monitor.OnChange(options => changed.TrySetResult(options.Message));

            await SeedAsync(new DerpConfigurationValue("Hot:Message", "after"));

            var changedMessage = await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var updatedScope = serviceProvider.CreateScope();

            Assert.Multiple(() =>
            {
                Assert.That(changedMessage, Is.EqualTo("after"));
                Assert.That(monitor.CurrentValue.Message, Is.EqualTo("after"));
                Assert.That(updatedScope.ServiceProvider.GetRequiredService<IOptionsSnapshot<HotOptions>>().Value.Message, Is.EqualTo("after"));
            });
        }
        finally
        {
            (configuration as IDisposable)?.Dispose();
        }
    }

    [Test]
    public async Task Optional_load_failure_retains_settings_and_recovers_on_the_next_load()
    {
        await SeedAsync(new DerpConfigurationValue("Hot:Message", "before"));
        var source = new DatabaseConfigurationSource
        {
            ConnectionString = ConfigurationTestConnectionStrings.Default,
            EnvironmentName = "Development",
            Optional = true,
            ReloadOnChange = false
        };
        using var provider = new DatabaseConfigurationProvider(source);
        provider.Load();
        Assert.That(provider.TryGet("Hot:Message", out var initial), Is.True);
        Assert.That(initial, Is.EqualTo("before"));

        // Point at an unreachable port without disturbing any database.
        source.ConnectionString = new NpgsqlConnectionStringBuilder(ConfigurationTestConnectionStrings.Default)
        {
            Port = 1, Timeout = 1, Pooling = false
        }.ConnectionString;
        provider.Load();
        Assert.That(provider.TryGet("Hot:Message", out var retained), Is.True);
        Assert.That(retained, Is.EqualTo("before"));

        await SeedAsync(new DerpConfigurationValue("Hot:Message", "after"));
        source.ConnectionString = ConfigurationTestConnectionStrings.Default;
        provider.Load();
        Assert.That(provider.TryGet("Hot:Message", out var recovered), Is.True);
        Assert.That(recovered, Is.EqualTo("after"));
    }

    private static IConfigurationRoot BuildConfiguration(
        bool reloadOnChange,
        TimeSpan? reloadInterval = null,
        string[]? commandLineArguments = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Derp"] = ConfigurationTestConnectionStrings.Default,
                ["Demo:YamlOnly"] = "from-yaml",
                ["Demo:DatabaseOverridesYaml"] = "from-yaml",
            })
            .AddDerpDatabaseConfiguration(options =>
            {
                options.EnvironmentName = "Development";
                options.Optional = false;
                options.ReloadOnChange = reloadOnChange;
                options.ReloadInterval = reloadInterval ?? TimeSpan.FromSeconds(30);
            })
            .AddEnvironmentVariables(EnvironmentVariablePrefix)
            .AddCommandLine(commandLineArguments ?? [])
            .Build();
    }

    private static async Task SeedAsync(params DerpConfigurationValue[] values)
    {
        await using var services = BuildConfigurationServices();
        await using var scope = services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IDerpConfigurationStore>();

        foreach (var value in values)
        {
            await store.SetAsync(value);
        }
    }

    private static ServiceProvider BuildConfigurationServices()
    {
        var services = new ServiceCollection();

        services.AddDerpConfiguration(options =>
        {
            options.ConnectionString = ConfigurationTestConnectionStrings.Default;
            options.EnableRetryOnFailure = false;
        });

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static void ClearEnvironmentVariables()
    {
        Environment.SetEnvironmentVariable($"{EnvironmentVariablePrefix}Demo__EnvironmentOverridesDatabase", null);
        Environment.SetEnvironmentVariable($"{EnvironmentVariablePrefix}Demo__CommandLineOverridesEnvironment", null);
    }

    private sealed class HotOptions
    {
        public string? Message { get; set; }
    }
}

internal static class ConfigurationTestConnectionStrings
{
    private const string ComposeDefault = "Host=localhost;Port=54329;Database=derp_configuration_test;Username=derp;Password=derp;Include Error Detail=true";

    public static string Default =>
        Environment.GetEnvironmentVariable("DERP_CONFIGURATION_TEST_POSTGRES_CONNECTION_STRING") ?? ComposeDefault;
}
