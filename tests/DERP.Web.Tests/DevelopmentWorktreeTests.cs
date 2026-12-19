using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using DERP.CLI;
using DERP.Development;
using DERP.Host.Runtime;
using Microsoft.Extensions.Configuration;

namespace DERP.Web.Tests;

public sealed class DevelopmentWorktreeTests
{
    [Test]
    public void HashAndPortPrecedenceAreStable()
    {
        const string path = "/checkouts/derp";
        var worktree = new DevelopmentWorktree(path, "id", null, false, "derp_test_checkout");
        var config = new ConfigurationManager();
        var automatic = DevelopmentPorts.Resolve(worktree, config);
        Assert.That(automatic.Preferred, Is.EqualTo(19632));
        Assert.That(automatic.Candidates(15000).Take(3), Is.EqualTo(new[] { 15000, 19632, 19633 }));
        Assert.That(DevelopmentPorts.Resolve(worktree with { IsMain = true }, config).Preferred, Is.EqualTo(5263));
        config.AddCommandLine(["--Development:Port=9999"]);
        Assert.That(DevelopmentPorts.Resolve(worktree, config).Candidates(15000), Is.EqualTo(new[] { 9999 }));
        config.AddCommandLine(["--urls=http://127.0.0.1:9000"]);
        Assert.That(DevelopmentPorts.Resolve(worktree, config).UsesWorktreeBinding, Is.False);
    }

    [Test]
    public void BranchChangesAndMultipleDetachedWorktreesPreserveDatabaseIsolation()
    {
        using var repo = new Worktrees();
        var first = DevelopmentWorktree.Discover(repo.First)!;
        var second = DevelopmentWorktree.Discover(repo.Second)!;
        Assert.That(first.Branch, Is.Null);
        Assert.That(second.Branch, Is.Null);
        Assert.That(first.Identity, Is.Not.EqualTo(second.Identity));
        Assert.That(first.DefaultDatabase, Is.Not.EqualTo(second.DefaultDatabase));
        Assert.That(first.DefaultDatabase, Does.StartWith("derp_checkout_"));
        var scripts = Path.Combine(repo.First, "scripts");
        Directory.CreateDirectory(scripts);
        var source = DevelopmentWorktree.Discover(TestContext.CurrentContext.TestDirectory)!;
        File.Copy(Path.Combine(source.Root, "scripts/local-db.sh"), Path.Combine(scripts, "local-db.sh"));
        Assert.That(Run(repo.First, "bash", "scripts/local-db.sh", "connection"), Is.EqualTo(first.LocalConnection(null)));
        Run(repo.First, "git", "switch", "-c", "before-rename");
        Run(repo.First, "git", "branch", "-m", "after-rename");
        var renamed = DevelopmentWorktree.Discover(Path.Combine(repo.First, DevelopmentWorktree.HostDirectory));
        Assert.That(renamed, Is.EqualTo(first with { Branch = "after-rename" }));
        Run(repo.Second, "git", "switch", "--ignore-other-worktrees", "after-rename");
        Assert.That(DevelopmentWorktree.Discover(repo.Second), Is.EqualTo(second with { Branch = "after-rename" }));
    }

    [Test]
    public async Task ConcurrentKestrelHostsFallBackReusePortsAndReportOnlyLiveInstances()
    {
        using var repo = new Worktrees();
        var first = DevelopmentWorktree.Discover(repo.First)!;
        var second = DevelopmentWorktree.Discover(repo.Second)!;
        // Force matching preferred ports, with space for both to fall back past an unrelated listener.
        var (minimum, preferred) = CollisionRange(first, second);
        using var unrelated = new TcpListener(IPAddress.Loopback, preferred);
        unrelated.Start();
        var range = new[] { $"--Development:PortMin={minimum}", $"--Development:PortMax={minimum + 2}" };
        var firstState = new DevelopmentState(first);
        var secondState = new DevelopmentState(second);
        using var firstHost = new HostProcess(repo.First, "Development", range);
        using var secondHost = new HostProcess(repo.Second, "Development", range);
        var listeners = await Task.WhenAll(firstHost.Listener(firstState), secondHost.Listener(secondState));
        Assert.That(listeners.Select(l => new Uri(l.ListeningUrls.Single()).Port),
            Is.EquivalentTo(Enumerable.Range(minimum, 3).Where(port => port != preferred)));
        Assert.That(listeners.Select(l => l.PreferredPort), Is.All.EqualTo(preferred));
        Assert.That(listeners[0].Database, Is.EqualTo(first.DefaultDatabase));
        Assert.That(listeners[1].Database, Is.EqualTo(second.DefaultDatabase));
        using var http = new HttpClient();
        foreach (var listener in listeners)
            Assert.That((await http.GetAsync(listener.ListeningUrls.Single() + "/livez")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var info = ReadInfo(repo.First))
        {
            Assert.That(info.RootElement.GetProperty("listeningUrl").GetString(), Is.EqualTo(listeners[0].ListeningUrls.Single()));
            Assert.That(info.RootElement.GetProperty("database").GetString(), Is.EqualTo(first.DefaultDatabase));
        }
        firstHost.Kill(); // Leave the state file behind, just like a hard kill.
        Assert.That(firstState.Listeners(), Is.Empty);
        using (var info = ReadInfo(repo.First))
            Assert.That(info.RootElement.GetProperty("listeningUrl").ValueKind, Is.EqualTo(JsonValueKind.Null));
        unrelated.Stop(); // Preferred is now free, but the previous assignment wins.
        using var restarted = new HostProcess(repo.First, "Development", range);
        var again = await restarted.Listener(firstState);
        Assert.That(again.ListeningUrls, Is.EqualTo(listeners[0].ListeningUrls));
    }

    [Test]
    public async Task ExplicitPortsNeverFallBackAndProductionIgnoresDevelopmentOptions()
    {
        using var repo = new Worktrees();
        var worktree = DevelopmentWorktree.Discover(repo.First)!;
        var state = new DevelopmentState(worktree);
        using var unrelated = new TcpListener(IPAddress.Loopback, 0);
        unrelated.Start();
        var port = ((IPEndPoint)unrelated.LocalEndpoint).Port;
        using (var explicitCollision = new HostProcess(repo.First, "Development", [$"--Development:Port={port}"]))
        {
            await explicitCollision.ExpectExit();
            Assert.That(explicitCollision.Logs, Does.Contain($"Development:Port {port} is").And.Contain("choose a different Development__Port"));
        }
        using (var exhausted = new HostProcess(repo.First, "Development", [$"--Development:PortMin={port}", $"--Development:PortMax={port}"]))
        {
            await exhausted.ExpectExit();
            Assert.That(exhausted.Logs, Does.Contain("No development HTTP port is available"));
        }
        unrelated.Stop();
        using (var explicitHost = new HostProcess(repo.First, "Development", [$"--Development:Port={port}",
                   "--ConnectionStrings:Derp=Host=127.0.0.1;Port=1;Database=derp_explicit;Username=derp"]))
        {
            var listener = await explicitHost.Listener(state);
            Assert.That(listener.ConfiguredPort, Is.EqualTo(port));
            Assert.That(listener.Database, Is.EqualTo("derp_explicit"));
            Assert.That(listener.ListeningUrls.Single(), Is.EqualTo($"http://127.0.0.1:{port}"));
        }
        using (var native = new HostProcess(repo.First, "Development", ["--Development:Port=-1", "--urls=http://127.0.0.1:0"]))
        {
            var listener = await native.Listener(state);
            Assert.That(listener.ConfiguredEndpoint, Is.EqualTo("http://127.0.0.1:0"));
            Assert.That(new Uri(listener.ListeningUrls.Single()).Port, Is.GreaterThan(0));
        }
        using var production = new HostProcess(repo.Second, "Production", ["--Development:PortMin=invalid", "--urls=http://127.0.0.1:0"]);
        await production.WaitFor(() => production.Logs.Contains("\"address\":\"http://127.0.0.1:", StringComparison.Ordinal));
        Assert.That(Directory.Exists(Path.Combine(repo.Second, ".derp-dev")), Is.False);
    }

    private static (int Minimum, int Preferred) CollisionRange(DevelopmentWorktree first, DevelopmentWorktree second)
    {
        var minimum = Random.Shared.Next(21000, 27000);
        var preferred = DevelopmentPorts.PreferredPort(first.Root, minimum, minimum + 2);
        Assert.That(DevelopmentPorts.PreferredPort(second.Root, minimum, minimum + 2), Is.EqualTo(preferred));
        return (minimum, preferred);
    }

    private static JsonDocument ReadInfo(string cwd) => JsonDocument.Parse(Run(cwd, "dotnet", typeof(CliApp).Assembly.Location, "dev", "info", "--json"));

    private static ProcessStartInfo StartInfo(string cwd, string executable, params string[] args)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var key in start.Environment.Keys.ToArray())
            if (key.StartsWith("DERP_", StringComparison.OrdinalIgnoreCase) || key.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("ConnectionStrings", StringComparison.OrdinalIgnoreCase) || key is "DOTNET_ENVIRONMENT" or "URLS")
                start.Environment.Remove(key);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    private static string Run(string cwd, string executable, params string[] args)
    {
        using var process = Process.Start(StartInfo(cwd, executable, args))!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        Assert.That(process.WaitForExit(15000), Is.True, $"{executable} timed out");
        Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
        return output.GetAwaiter().GetResult().Trim();
    }

    private sealed class Worktrees : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("derp-instance-tests-").FullName;
        public string First { get; }
        public string Second { get; }

        public Worktrees()
        {
            var directory = Path.Combine(root, DevelopmentWorktree.HostDirectory);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "DERP.Host.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(directory, "appsettings.yaml"), "ConnectionStrings:\n  Derp: 'Host=127.0.0.1;Port=1;Database=derp_base;Username=derp'\n");
            Run(root, "git", "init", "-q");
            Run(root, "git", "add", ".");
            Run(root, "git", "-c", "user.name=DERP Tests", "-c", "user.email=derp@example.test", "-c", "commit.gpgsign=false", "commit", "-qm", "Test checkout");
            First = Path.Combine(root, "first", "checkout");
            Run(root, "git", "worktree", "add", "--detach", First);
            var canonicalFirst = DevelopmentWorktree.Discover(First)!.Root;
            var parent = Path.GetDirectoryName(Path.GetDirectoryName(canonicalFirst))!;
            var offset = DevelopmentPorts.PreferredPort(canonicalFirst, 0, 2);
            Second = Enumerable.Range(0, 100).Select(i => Path.Combine(parent, $"second-{i}", "checkout"))
                .First(path => DevelopmentPorts.PreferredPort(path, 0, 2) == offset);
            Run(root, "git", "worktree", "add", "--detach", Second);
        }

        public void Dispose() => Directory.Delete(root, recursive: true);
    }

    private sealed class HostProcess : IDisposable
    {
        private readonly Process process;
        private readonly ConcurrentQueue<string> logs = new();
        public string Logs => string.Join('\n', logs);

        public HostProcess(string worktree, string environment, string[] args)
        {
            var cwd = Path.Combine(worktree, DevelopmentWorktree.HostDirectory);
            var start = StartInfo(cwd, "dotnet", [typeof(RuntimeOptions).Assembly.Location, "--roles=api", .. args]);
            start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
            process = Process.Start(start)!;
            process.OutputDataReceived += (_, line) => { if (line.Data is not null) logs.Enqueue(line.Data); };
            process.ErrorDataReceived += (_, line) => { if (line.Data is not null) logs.Enqueue(line.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        public async Task<DevelopmentListener> Listener(DevelopmentState state)
        {
            DevelopmentListener? listener = null;
            await WaitFor(() => (listener = state.Listeners().SingleOrDefault(l => l.ProcessId == process.Id)) is not null);
            return listener!;
        }

        public async Task WaitFor(Func<bool> condition)
        {
            var elapsed = Stopwatch.StartNew();
            while (!condition() && !process.HasExited && elapsed.Elapsed < TimeSpan.FromSeconds(25))
                await Task.Delay(50);
            Assert.That(condition(), Is.True, Logs);
        }

        public async Task ExpectExit()
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(25));
            Assert.That(process.ExitCode, Is.Not.Zero, Logs);
        }

        public void Kill()
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }

        public void Dispose() { Kill(); process.Dispose(); }
    }
}
