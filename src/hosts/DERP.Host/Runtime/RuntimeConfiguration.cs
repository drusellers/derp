using DERP.Configuration;

namespace DERP.Host.Runtime;

/// <summary>Identical bootstrap precedence for every runtime role. No schema creation.</summary>
public static class RuntimeConfiguration
{
    public static void Configure(ConfigurationManager configuration, IHostEnvironment environment, string[] args)
    {
        if (!File.Exists(Path.Combine(environment.ContentRootPath, "appsettings.yaml")))
            environment.ContentRootPath = AppContext.BaseDirectory;
        configuration.Sources.Clear();
        configuration.SetBasePath(environment.ContentRootPath)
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
    }
}
