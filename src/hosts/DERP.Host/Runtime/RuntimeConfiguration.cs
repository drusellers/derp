using DERP.Configuration;
using Microsoft.Extensions.FileProviders;

namespace DERP.Host.Runtime;

/// <summary>Identical bootstrap precedence for every runtime role. No schema creation.</summary>
public static class RuntimeConfiguration
{
    public static IFileProvider Configure(ConfigurationManager configuration, IHostEnvironment environment, string[] args)
    {
        if (!File.Exists(Path.Combine(environment.ContentRootPath, "appsettings.yaml")))
        {
            environment.ContentRootPath = AppContext.BaseDirectory;
            environment.ContentRootFileProvider = new PhysicalFileProvider(environment.ContentRootPath);
        }
        configuration.Sources.Clear();
        // SetBasePath allocates an unowned PhysicalFileProvider. Configuration providers dispose
        // their subscriptions, not that file provider; repeated hosts can exhaust native watchers.
        configuration.SetFileProvider(environment.ContentRootFileProvider)
            .AddYamlFile("appsettings.yaml", optional: false, reloadOnChange: true)
            .AddYamlFile($"appsettings.{environment.EnvironmentName}.yaml", optional: true, reloadOnChange: true);
        var bootstrap = new ConfigurationBuilder().AddConfiguration(configuration)
            .AddEnvironmentVariables().AddCommandLine(args).Build();
        using var bootstrapLifetime = bootstrap as IDisposable;
        var connection = bootstrap.GetConnectionString("Derp");
        configuration.AddDerpDatabaseConfiguration(o =>
        {
            o.ConnectionString = connection;
            o.EnvironmentName = environment.EnvironmentName;
            o.Optional = true;
            o.ReloadOnChange = true;
        }).AddEnvironmentVariables("DOTNET_").AddEnvironmentVariables("ASPNETCORE_")
            .AddEnvironmentVariables().AddCommandLine(args);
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
