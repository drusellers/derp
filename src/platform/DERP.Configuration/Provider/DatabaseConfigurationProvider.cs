using Microsoft.Extensions.Configuration;
using Npgsql;
using Serilog;

namespace DERP.Configuration;

public sealed class DatabaseConfigurationProvider : ConfigurationProvider, IDisposable
{
    private readonly DatabaseConfigurationSource source;
    private readonly CancellationTokenSource reloadCancellation = new();
    private readonly SemaphoreSlim reloadLock = new(1, 1);
    private Task? reloadTask;
    private bool disposed;

    public DatabaseConfigurationProvider(DatabaseConfigurationSource source)
    {
        this.source = source;
    }

    public override void Load()
    {
        if (!string.IsNullOrWhiteSpace(source.ConnectionString))
        {
            var identity = new NpgsqlConnectionStringBuilder(source.ConnectionString);
            Log.Information("Loading database configuration from {DatabaseHost}:{DatabasePort}/{DatabaseName} for environment {EnvironmentName}; polling {ReloadOnChange} every {ReloadInterval}",
                identity.Host, identity.Port, identity.Database, source.EnvironmentName, source.ReloadOnChange, source.ReloadInterval);
        }

        var loaded = LoadFromDatabase(CancellationToken.None).GetAwaiter().GetResult();
        if (loaded is not null)
        {
            Data = loaded;
            Log.Information("Database configuration loaded for environment {EnvironmentName}: {SettingCount} settings",
                source.EnvironmentName, Data.Count);
        }
        StartReloadLoop();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        reloadCancellation.Cancel();
        reloadCancellation.Dispose();
        reloadLock.Dispose();
        GC.SuppressFinalize(this);
    }

    private void StartReloadLoop()
    {
        if (!source.ReloadOnChange || reloadTask is not null)
        {
            return;
        }

        reloadTask = Task.Run(ReloadLoopAsync);
    }

    private async Task ReloadLoopAsync()
    {
        using var timer = new PeriodicTimer(source.ReloadInterval);

        while (!reloadCancellation.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(reloadCancellation.Token))
                {
                    break;
                }

                await ReloadAsync(reloadCancellation.Token);
            }
            catch (OperationCanceledException) when (reloadCancellation.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ReloadAsync(CancellationToken cancellationToken)
    {
        await reloadLock.WaitAsync(cancellationToken);
        try
        {
            var latestData = await LoadFromDatabase(cancellationToken);

            if (latestData is not null && HasChanged(Data, latestData))
            {
                Data = latestData;
                Log.Information("Database configuration reloaded for environment {EnvironmentName}: {SettingCount} settings",
                    source.EnvironmentName, Data.Count);
                OnReload();
            }
        }
        finally
        {
            reloadLock.Release();
        }
    }

    private async Task<IDictionary<string, string?>?> LoadFromDatabase(CancellationToken cancellationToken)
    {
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(source.ConnectionString))
        {
            Log.Warning("Database configuration skipped: connection string {ConnectionStringName} is not configured", source.ConnectionStringName);
            return null;
        }

        try
        {
            // Log only database identity, never the connection string or setting values.
            var identity = new NpgsqlConnectionStringBuilder(source.ConnectionString);
            Log.Debug("Loading database configuration from {DatabaseHost}:{DatabasePort}/{DatabaseName} for environment {EnvironmentName}",
                identity.Host, identity.Port, identity.Database, source.EnvironmentName);
            await using var connection = new NpgsqlConnection(source.ConnectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = """
                select key, value
                from configuration.configuration_entries
                where is_active = true
                  and is_deleted = false
                  and (environment_name = '' or environment_name = @environment_name)
                order by case when environment_name = '' then 0 else 1 end, key
                """;
            command.Parameters.AddWithValue("environment_name", ConfigurationKeys.NormalizeEnvironmentName(source.EnvironmentName));

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = reader.GetString(0);
                var value = reader.GetString(1);
                data[key] = value;
            }
        }
        catch (Exception exception) when (source.Optional && IsOptionalLoadFailure(exception))
        {
            // Do not log exception messages: PostgreSQL error detail can contain setting values.
            Log.Warning("Database configuration load failed for environment {EnvironmentName}; retaining existing settings. Failure type {FailureType}, SQL state {SqlState}",
                source.EnvironmentName, exception.GetType().Name, (exception as PostgresException)?.SqlState);
            return null;
        }

        return data;
    }

    private static bool HasChanged(IDictionary<string, string?> current, IDictionary<string, string?> latest)
    {
        if (current.Count != latest.Count)
        {
            return true;
        }

        foreach (var (key, latestValue) in latest)
        {
            if (!current.TryGetValue(key, out var currentValue) || !string.Equals(currentValue, latestValue, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOptionalLoadFailure(Exception exception) => exception switch
    {
        PostgresException postgresException when postgresException.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName => true,
        NpgsqlException => true,
        TimeoutException => true,
        InvalidOperationException => true,
        _ => false,
    };
}
