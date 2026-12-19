using System.CommandLine;
using DERP.Development;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Development()
    {
        var command = new Command("dev", "Inspect the local development worktree.");
        var info = new Command("info", "Show this worktree's database, port preference and live HTTP listeners without opening a database.");
        info.SetAction(parse =>
        {
            try
            {
                var worktree = DevelopmentWorktree.Discover(Environment.CurrentDirectory)
                    ?? throw new ArgumentException("Run dev info from within a DERP Git worktree.");
                using var files = new PhysicalFileProvider(Path.Combine(worktree.Root, DevelopmentWorktree.HostDirectory));
                var builder = new ConfigurationBuilder().SetFileProvider(files);
                DevelopmentConfiguration.AddFiles(builder, "Development", worktree);
                var configuration = builder.AddStartupOverrides([]).Build();
                using var configurationLifetime = configuration as IDisposable;
                var ports = DevelopmentPorts.Resolve(worktree, configuration);
                var state = new DevelopmentState(worktree);
                var listeners = state.Listeners();
                var single = listeners.Count == 1 ? listeners[0] : null;
                var configuredDatabase = DevelopmentConfiguration.DatabaseName(
                    parse.GetValue(connection) ?? configuration.GetConnectionString("Derp"));
                new CliOutput(output).Write(new
                {
                    worktree.Identity,
                    Branch = worktree.Branch ?? "(detached HEAD)",
                    WorktreePath = worktree.Root,
                    ConfiguredDatabase = configuredDatabase,
                    Database = single is null ? configuredDatabase : single.Database,
                    ConfiguredPort = single is null ? ports.ExplicitPort : single.ConfiguredPort,
                    ConfiguredEndpoint = single is null ? ports.ConfiguredEndpoint : single.ConfiguredEndpoint,
                    PreferredPort = single?.PreferredPort ?? ports.Preferred,
                    state.AssignedPort,
                    ListeningUrl = single?.ListeningUrls.FirstOrDefault(),
                    RunningInstances = listeners.Select(l => new { l.ProcessId, l.Database, l.ListeningUrls })
                }, JsonOutput(parse));
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException
                or System.ComponentModel.Win32Exception)
            { return Failure(parse, 2, ex.Message); }
        });
        command.Subcommands.Add(info);
        return command;
    }
}
