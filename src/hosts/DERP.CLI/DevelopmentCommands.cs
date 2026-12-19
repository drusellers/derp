using System.CommandLine;
using System.CommandLine.Parsing;
using System.Diagnostics;
using System.Text.Json;
using DERP.Development;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Development()
    {
        var command = new Command("dev", "Inspect and provision local development dependencies.");
        var info = new Command("info", "Show this worktree's database, PostgreSQL dependency, and live HTTP listeners without opening a database.");
        info.SetAction(parse => RunDevelopment(parse, worktree => Task.FromResult<object>(DevelopmentInfo(parse, worktree))));
        command.Subcommands.Add(info);
        var list = new Command("list", "List labeled development PostgreSQL resources and any existing shared Compose container.");
        list.SetAction(parse => RunDevelopment(parse, worktree =>
        {
            var docker = DevelopmentDocker.Local(worktree);
            return Task.FromResult<object>(new { Containers = docker.List(), ManagedVolumes = docker.ListVolumes() });
        }));
        command.Subcommands.Add(list);
        foreach (var name in new[] { "init", "start", "stop", "clean" })
        {
            var lifecycle = new Command(name, name switch
            {
                "init" => "Start PostgreSQL, create this worktree's database if missing, and apply migrations.",
                "start" => "Provision or start the selected PostgreSQL dependency without creating a database.",
                "stop" => "Stop this worktree's dedicated PostgreSQL container without deleting data.",
                _ => "Permanently remove this worktree's dedicated PostgreSQL container and volume."
            });
            var dedicated = new Option<bool>("--dedicated") { Description = "Target this worktree's dedicated PostgreSQL container." };
            lifecycle.Options.Add(dedicated);
            var shared = new Option<bool>("--shared") { Description = "Select shared PostgreSQL (the default for new worktrees)." };
            var confirm = new Option<bool>("--yes") { Description = "Confirm permanent deletion of the dedicated volume and all databases in it." };
            if (name is "init" or "start") lifecycle.Options.Add(shared);
            if (name == "clean") lifecycle.Options.Add(confirm);
            lifecycle.SetAction((parse, ct) => RunDevelopment(parse, async worktree =>
            {
                if (parse.GetValue(connection) is not null)
                    throw new ArgumentException("Development lifecycle commands use only the Docker dependency; --connection is not supported.");
                var docker = DevelopmentDocker.Local(worktree);
                var useDedicated = parse.GetValue(dedicated);
                var useShared = name is "init" or "start" && parse.GetValue(shared);
                if (useDedicated && useShared) throw new ArgumentException("Choose --shared or --dedicated, not both.");
                using var developmentLock = LockDevelopment(worktree);
                useDedicated = useDedicated || !useShared && docker.DedicatedSelected;
                if (name == "stop") return docker.Stop(useDedicated);
                if (name == "clean") return docker.Clean(useDedicated, parse.GetValue(confirm));
                var database = Environment.GetEnvironmentVariable("DERP_DB");
                if (name == "init")
                {
                    _ = worktree.LocalConnection(database); // Validate before provisioning anything.
                    if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ConnectionStrings__Derp")))
                        throw new ArgumentException("Unset ConnectionStrings__Derp before dev init. Use DERP_DB to select a name on the Docker dependency.");
                }
                var dependency = await docker.Start(useDedicated, ct);
                if (name == "start")
                {
                    docker.Select(useDedicated);
                    return dependency;
                }
                var connectionString = worktree.LocalConnection(database, dependency.Port!.Value);
                await InitializeDevelopmentDatabase(worktree, connectionString, ct);
                docker.Select(useDedicated);
                return new { Database = DevelopmentConfiguration.DatabaseName(connectionString), Dependency = dependency };
            }));
            command.Subcommands.Add(lifecycle);
        }
        return command;
    }

    private static DevelopmentWorktree FindDevelopmentWorktree() => DevelopmentWorktree.Discover(Environment.CurrentDirectory)
        ?? throw new ArgumentException("Run this command from within a DERP Git worktree.");

    private static string? SelectedDevelopmentConnection()
    {
        if (DevelopmentWorktree.Discover(Environment.CurrentDirectory) is not { } worktree ||
            !DevelopmentDocker.Local(worktree).DedicatedSelected) return null;
        using var files = new PhysicalFileProvider(Path.Combine(worktree.Root, DevelopmentWorktree.HostDirectory));
        var builder = new ConfigurationBuilder().SetFileProvider(files);
        DevelopmentConfiguration.AddFiles(builder, "Development", worktree);
        var configuration = builder.AddStartupOverrides([]).Build();
        using var lifetime = configuration as IDisposable;
        return DevelopmentConfiguration.ResolveConnection(configuration, worktree);
    }

    private async Task<int> RunDevelopment(ParseResult parse, Func<DevelopmentWorktree, Task<object>> action)
    {
        try
        {
            var result = await action(FindDevelopmentWorktree());
            new CliOutput(output).Write(result, JsonOutput(parse));
            return 0;
        }
        catch (OperationCanceledException) { return Failure(parse, 130, "Command cancelled."); }
        catch (NpgsqlException) { return Failure(parse, 2, "Could not initialize the development database. Check PostgreSQL readiness, credentials and permissions."); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { return Failure(parse, 2, ex.Message); }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        { return Failure(parse, 2, "Docker returned unexpected inspection data. Check the active context and Docker version."); }
    }

    private object DevelopmentInfo(ParseResult parse, DevelopmentWorktree worktree)
    {
        using var files = new PhysicalFileProvider(Path.Combine(worktree.Root, DevelopmentWorktree.HostDirectory));
        var builder = new ConfigurationBuilder().SetFileProvider(files);
        DevelopmentConfiguration.AddFiles(builder, "Development", worktree);
        var configuration = builder.AddStartupOverrides([]).Build();
        using var configurationLifetime = configuration as IDisposable;
        var ports = DevelopmentPorts.Resolve(worktree, configuration);
        var state = new DevelopmentState(worktree);
        var listeners = state.Listeners();
        var single = listeners.Count == 1 ? listeners[0] : null;
        var docker = DevelopmentDocker.Local(worktree);
        var dedicated = docker.DedicatedSelected;
        PostgresDependency? dependency = null;
        string? diagnostic = null;
        try { dependency = docker.Status(dedicated); }
        catch (InvalidOperationException ex) { diagnostic = ex.Message; }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { diagnostic = "Docker returned unexpected inspection data."; }
        var databaseOverride = Environment.GetEnvironmentVariable("DERP_DB");
        var explicitConnection = parse.GetValue(connection) ?? configuration.GetConnectionString("Derp");
        var defaultConnection = explicitConnection is null ? worktree.LocalConnection(databaseOverride, dedicated ? dependency?.Port : null) : null;
        var configuredDatabase = DevelopmentConfiguration.DatabaseName(explicitConnection ?? defaultConnection);
        var configured = !string.IsNullOrWhiteSpace(explicitConnection ?? defaultConnection)
            ? new NpgsqlConnectionStringBuilder(explicitConnection ?? defaultConnection) : null;
        return new
        {
            worktree.Identity,
            Branch = worktree.Branch ?? "(detached HEAD)",
            WorktreePath = worktree.Root,
            ConfiguredDatabase = configuredDatabase,
            Database = single is null ? configuredDatabase : single.Database,
            DatabaseHost = dedicated && explicitConnection is null && dependency?.Port is null ? null : configured?.Host,
            DatabasePort = dedicated && explicitConnection is null && dependency?.Port is null ? null : configured?.Port,
            PostgresMode = dedicated ? "dedicated" : "shared",
            Dependency = dependency,
            DependencyDiagnostic = diagnostic,
            ConfiguredPort = single is null ? ports.ExplicitPort : single.ConfiguredPort,
            ConfiguredEndpoint = single is null ? ports.ConfiguredEndpoint : single.ConfiguredEndpoint,
            PreferredPort = single?.PreferredPort ?? ports.Preferred,
            state.AssignedPort,
            ListeningUrl = single?.ListeningUrls.FirstOrDefault(),
            RunningInstances = listeners.Select(l => new { l.ProcessId, l.Database, l.ListeningUrls })
        };
    }

    private static FileStream LockDevelopment(DevelopmentWorktree worktree)
    {
        var path = Path.Combine(worktree.Root, ".derp-dev");
        Directory.CreateDirectory(path);
        try { return File.Open(Path.Combine(path, "postgres.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw new InvalidOperationException("Could not lock this worktree's PostgreSQL lifecycle. Wait for other dev commands to finish and retry."); }
    }

    private static async Task InitializeDevelopmentDatabase(DevelopmentWorktree worktree, string connection, CancellationToken ct)
    {
        var target = new NpgsqlConnectionStringBuilder(connection) { Timeout = 5, CommandTimeout = 120 };
        var admin = new NpgsqlConnectionStringBuilder(target.ConnectionString) { Database = "postgres", Pooling = false };
        await using var session = new NpgsqlConnection(admin.ConnectionString);
        await session.OpenAsync(ct);
        await using var command = session.CreateCommand();
        command.Parameters.AddWithValue("name", target.Database!);
        // Reuse the legacy create lock and hold it through migration to serialize
        // two dev init commands targeting the same DB. No transaction around CREATE DATABASE.
        command.CommandText = "SELECT pg_advisory_lock(hashtext('derp-local-create'), hashtext(@name))";
        await command.ExecuteNonQueryAsync(ct);
        command.CommandText = "SELECT EXISTS (SELECT FROM pg_database WHERE datname = @name)";
        if (await command.ExecuteScalarAsync(ct) is false)
        {
            using var quoting = new NpgsqlCommandBuilder();
            command.CommandText = "CREATE DATABASE " + quoting.QuoteIdentifier(target.Database!);
            await command.ExecuteNonQueryAsync(ct);
        }
        await using (var database = new NpgsqlConnection(target.ConnectionString))
        {
            await database.OpenAsync(ct);
            await using var extensions = database.CreateCommand();
            extensions.CommandText = await File.ReadAllTextAsync(Path.Combine(worktree.Root, "scripts/database-monitor-extension.sql"), ct);
            await extensions.ExecuteNonQueryAsync(ct);
        }
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = worktree.Root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "run", "--project", "src/hosts/DERP.Migrations", "--", "update" }) start.ArgumentList.Add(arg);
        start.Environment["ConnectionStrings__Derp"] = connection;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the DERP migration runner.");
        var drain = Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null), process.StandardError.BaseStream.CopyToAsync(Stream.Null));
        try { await process.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }
        await drain;
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"DERP migrations failed for {target.Database} (exit {process.ExitCode}). Build DERP.Migrations and retry dev init; the database was not dropped.");
    }
}