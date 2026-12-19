using DERP.Configuration;
using DERP.Development;
using Microsoft.Extensions.FileProviders;

namespace DERP.Host.Runtime;

/// <summary>Identical bootstrap precedence for every runtime role. No schema creation.</summary>
public static class RuntimeConfiguration
{
    public static IFileProvider Configure(ConfigurationManager configuration, IHostEnvironment environment, string[] args,
        string? cliRoles = null, Action<IConfiguration>? captureStartup = null, DevelopmentWorktree? worktree = null)
    {
        if (!File.Exists(Path.Combine(environment.ContentRootPath, "appsettings.yaml")))
        {
            environment.ContentRootPath = AppContext.BaseDirectory;
            environment.ContentRootFileProvider = new PhysicalFileProvider(environment.ContentRootPath);
        }
        configuration.Sources.Clear();
        // SetBasePath allocates an unowned PhysicalFileProvider. Configuration providers dispose
        // their subscriptions, not that file provider; repeated hosts can exhaust native watchers.
        configuration.SetFileProvider(environment.ContentRootFileProvider);
        DevelopmentConfiguration.AddFiles(configuration, environment.EnvironmentName, worktree, reloadOnChange: true);
        var bootstrapBuilder = new ConfigurationBuilder().AddConfiguration(configuration);
        var bootstrap = (worktree is null ? bootstrapBuilder.AddEnvironmentVariables().AddCommandLine(args)
            : bootstrapBuilder.AddStartupOverrides(args)).Build();
        using var bootstrapLifetime = bootstrap as IDisposable;
        captureStartup?.Invoke(bootstrap);
        // The configuration provider connects before database-backed runtime options are known.
        var label = "derp/bootstrap";
        try { label = DERP.Data.PostgresApplicationName.ForRoles(RuntimeOptions.Read(bootstrap, environment.EnvironmentName, cliRoles).Roles); }
        catch (ArgumentException) { /* Final runtime option validation still runs after configuration loads. */ }
        var startupConnection = DevelopmentConfiguration.ResolveConnection(bootstrap, worktree);
        var connection = DERP.Data.PostgresApplicationName.Apply(startupConnection, label);
        configuration.AddDerpDatabaseConfiguration(o =>
        {
            o.ConnectionString = connection;
            o.EnvironmentName = environment.EnvironmentName;
            o.Optional = true;
            o.ReloadOnChange = true;
        }).AddStartupOverrides(args);
        // In a local checkout the configuration database cannot redirect the runtime to a
        // different database than the one configured at startup.
        if (worktree is not null)
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
                { ["ConnectionStrings:Derp"] = startupConnection });
        return environment.ContentRootFileProvider;
    }

    // Attach to the ACTUAL host: background deployments abandon the bootstrap Web builder.
    // Also covers a fallback provider that the hosting environment did not originally create.
    public static void AddFileProviderLifetime(IServiceCollection services, IFileProvider files) =>
        services.AddSingleton<IHostedService>(_ => new FileProviderLifetime(files));

    private sealed class FileProviderLifetime(IFileProvider files) : IHostedService, IDisposable
    {
        public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
        public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
        public void Dispose() => (files as IDisposable)?.Dispose();
    }
}
