using Microsoft.Extensions.Configuration;
using Npgsql;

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
        Data = LoadFromDatabase(CancellationToken.None).GetAwaiter().GetResult();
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

            if (HasChanged(Data, latestData))
            {
                Data = latestData;
                OnReload();
            }
        }
        finally
        {
            reloadLock.Release();
        }
    }

    private async Task<IDictionary<string, string?>> LoadFromDatabase(CancellationToken cancellationToken)
    {
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(source.ConnectionString))
        {
            return data;
        }

        try
        {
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
            return data;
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
