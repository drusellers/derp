using DERP.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.DatabaseAdministration;

public static class DatabaseAdministrationServices
{
    public static IServiceCollection AddDatabaseAdministration(this IServiceCollection services)
    {
        services.TryAddSingleton(new DatabaseMonitoringOptions());
        services.TryAddSingleton<MonitoringDataSource>();
        services.TryAddSingleton(sp => new DatabaseSetupProbe(sp.GetRequiredService<MonitoringDataSource>(),
            sp.GetRequiredService<DatabaseMonitoringOptions>()));
        services.TryAddScoped<IDatabaseDiagnostics, PostgresDiagnostics>();
        return services;
    }
}

internal sealed class MonitoringDataSource(DatabaseMonitoringOptions options) : IAsyncDisposable
{
    private readonly Lazy<NpgsqlDataSource> source = new(() => Create(options.ConnectionString));

    public ValueTask<NpgsqlConnection> Open(CancellationToken ct) => source.Value.OpenConnectionAsync(ct);

    private static NpgsqlDataSource Create(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection)) throw new DatabaseUnavailableException("database_monitor_unconfigured");
        try
        {
            var settings = new NpgsqlConnectionStringBuilder(PostgresApplicationName.Apply(connection, "derp/monitor"))
            {
                Timeout = 3,
                CommandTimeout = 4,
                MaxPoolSize = 4,
                IncludeErrorDetail = false,
                LogParameters = false,
                Multiplexing = false,
                Enlist = false,
                NoResetOnClose = false
            };
            if (string.IsNullOrWhiteSpace(settings.Database))
                throw new DatabaseUnavailableException("database_monitor_configuration_invalid");
            return NpgsqlDataSource.Create(settings.ConnectionString);
        }
        catch (ArgumentException) { throw new DatabaseUnavailableException("database_monitor_configuration_invalid"); }
        catch (FormatException) { throw new DatabaseUnavailableException("database_monitor_configuration_invalid"); }
    }

    public ValueTask DisposeAsync() => source.IsValueCreated ? source.Value.DisposeAsync() : ValueTask.CompletedTask;
}
