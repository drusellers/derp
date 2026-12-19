using System.Text.Json;
using DERP.Development;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NUnit.Framework;

namespace DERP.CLI.Tests;

public sealed class DevelopmentDockerTests
{
    [Test]
    public async Task DedicatedStartUsesLoopbackDynamicPortAndReusesVolume()
    {
        var engine = new FakeDocker();
        var first = new DevelopmentDocker(Worktree('a'), engine.Run);
        var second = new DevelopmentDocker(Worktree('b'), engine.Run);
        var started = await first.Start(true, CancellationToken.None);
        var other = await second.Start(true, CancellationToken.None);
        Assert.That(started.Port, Is.Not.EqualTo(other.Port));
        var create = engine.Calls.First(a => a is ["container", "create", ..]);
        Assert.That(create, Does.Contain("127.0.0.1::5432").And.Contain("derp.managed=true").And.Contain("derp.environment=development")
            .And.Contain("derp.instance=" + Worktree('a').Identity).And.Contain("derp.role=postgres").And.Contain(DevelopmentDocker.Image)
            .And.Contain("shared_preload_libraries=pg_search,pg_stat_statements"));
        Assert.That(create, Does.Contain($"type=volume,source={started.Volume},target=/var/lib/postgresql"));
        Assert.That(await first.Start(true, CancellationToken.None), Is.EqualTo(started));
        Assert.That(first.Stop(true), Has.Property(nameof(PostgresDependency.Port)).Null);
        var restarted = await first.Start(true, CancellationToken.None);
        Assert.That(restarted.Port, Is.Not.EqualTo(started.Port));
        Assert.That(restarted.Id, Is.EqualTo(started.Id));
        Assert.That(restarted.Volume, Is.EqualTo(started.Volume));
        Assert.That(first.List().Select(x => x.Ownership), Is.EquivalentTo(new[] { "worktree", "other-worktree" }));
        Assert.That(first.ListVolumes(), Is.EquivalentTo(new[] { started.Volume, other.Volume }));
        Assert.That(engine.Calls.Count(a => a is ["volume", "create", ..]), Is.EqualTo(2));
        Assert.That(engine.Calls.Count(a => a is ["container", "create", ..]), Is.EqualTo(2));
        Assert.That(first.Clean(true, true).Status, Is.EqualTo("missing"));
        Assert.That(first.Clean(true, true).Status, Is.EqualTo("missing"));
        Assert.That(second.Status(true), Is.EqualTo(other));
        Assert.That(engine.Calls.Where(a => a is ["container", "rm", ..]).Single(), Is.EqualTo(new[] { "container", "rm", started.Id }));
        Assert.That(engine.Calls.Where(a => a is ["volume", "rm", ..]).Single(), Is.EqualTo(new[] { "volume", "rm", started.Volume }));
    }

    [Test]
    public async Task ResolverRechecksDedicatedPortAndDoesNotFallBackWhenStopped()
    {
        var path = Directory.CreateTempSubdirectory("derp-docker-config-");
        try
        {
            var worktree = Worktree('a') with { Root = path.FullName };
            var engine = new FakeDocker();
            var docker = new DevelopmentDocker(worktree, engine.Run);
            docker.Select(true);
            Assert.Throws<InvalidOperationException>(() => DevelopmentConfiguration.LocalConnection(worktree, docker));
            var first = await docker.Start(true, CancellationToken.None);
            var connection = new NpgsqlConnectionStringBuilder(DevelopmentConfiguration.LocalConnection(worktree, docker));
            Assert.That(connection.Host, Is.EqualTo("127.0.0.1"));
            Assert.That(connection.Port, Is.EqualTo(first.Port));
            docker.Stop(true);
            Assert.Throws<InvalidOperationException>(() => DevelopmentConfiguration.LocalConnection(worktree, docker));
            await docker.Start(true, CancellationToken.None);
            Assert.That(new NpgsqlConnectionStringBuilder(DevelopmentConfiguration.LocalConnection(worktree, docker)).Port,
                Is.Not.EqualTo(connection.Port));
            var settings = new ConfigurationManager { ["ConnectionStrings:Derp"] = "Host=manual;Database=selected" };
            Assert.That(DevelopmentConfiguration.ResolveConnection(settings, worktree), Is.EqualTo("Host=manual;Database=selected"));
            docker.Select(false);
            Assert.That(new NpgsqlConnectionStringBuilder(DevelopmentConfiguration.LocalConnection(worktree, docker)).Port, Is.EqualTo(54329));
        }
        finally { path.Delete(recursive: true); }
    }

    [Test]
    public async Task SharedProvisioningConvergesOnDockerNameAndNeverStopsOrCleansIt()
    {
        var engine = new FakeDocker { SimulateCreateRace = true };
        var first = new DevelopmentDocker(Worktree('a'), engine.Run);
        var second = new DevelopmentDocker(Worktree('b'), engine.Run);
        var dependency = await first.Start(false, CancellationToken.None);
        Assert.That(await second.Start(false, CancellationToken.None), Is.EqualTo(dependency));
        Assert.That(dependency.Ownership, Is.EqualTo("shared-managed"));
        Assert.That(dependency.Port, Is.EqualTo(54329));
        Assert.That(engine.Calls.Single(a => a is ["container", "create", ..]), Does.Contain("127.0.0.1:54329:5432"));
        Assert.Throws<ArgumentException>(() => first.Stop(false));
        Assert.Throws<ArgumentException>(() => first.Clean(false, true));
        Assert.Throws<ArgumentException>(() => first.Clean(true, false));
        Assert.That(engine.Calls.Any(a => a is ["container", "stop" or "rm", ..] or ["volume", "rm", ..]), Is.False);
    }

    [Test]
    public async Task NeverMutatesLookalikeContainersOrForeignVolumes()
    {
        var engine = new FakeDocker();
        var docker = new DevelopmentDocker(Worktree('a'), engine.Run);
        var dependency = await docker.Start(true, CancellationToken.None);
        engine.OverrideContainerOwner = Worktree('b').Identity;
        Assert.Throws<InvalidOperationException>(() => docker.Stop(true));
        Assert.Throws<InvalidOperationException>(() => docker.Clean(true, true));
        engine.OverrideContainerOwner = null;
        engine.Volumes[dependency.Volume]["derp.instance"] = Worktree('b').Identity;
        Assert.Throws<InvalidOperationException>(() => docker.Clean(true, true));
        Assert.ThrowsAsync<InvalidOperationException>(() => docker.Start(true, CancellationToken.None));
        Assert.That(engine.Calls.Any(a => a is ["container", "stop" or "rm", ..] or ["volume", "rm", ..]), Is.False);
    }

    [Test]
    public async Task RecognizesLegacyComposeWithoutOwnershipAndRejectsAnOrphanedLegacyVolume()
    {
        var engine = new FakeDocker();
        engine.Volumes.Add("derp_derp_postgres_data", []);
        var docker = new DevelopmentDocker(Worktree('a'), engine.Run);
        Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => docker.Start(false, CancellationToken.None))!.Message,
            Does.Contain("legacy Compose volume"));
        engine.AddLegacyContainer();
        var dependency = await docker.Start(false, CancellationToken.None);
        Assert.That(dependency.Ownership, Is.EqualTo("shared-compose"));
        Assert.That(dependency.Port, Is.EqualTo(54329));
        Assert.That(engine.Calls.Any(a => a is ["container" or "volume", "create", ..]), Is.False);
    }

    [TestCase("ssh://remote", true, "local Docker context")]
    [TestCase("unix:///local.sock", false, "contact the Docker daemon")]
    public void UnusableDockerNeverAttemptsMutation(string context, bool daemon, string message)
    {
        var engine = new FakeDocker { Context = context, DaemonAvailable = daemon };
        var docker = new DevelopmentDocker(Worktree('a'), engine.Run);
        Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => docker.Start(true, CancellationToken.None))!.Message, Does.Contain(message));
        Assert.That(engine.Calls.All(a => a[0] is "context" or "info"), Is.True);
    }

    private static DevelopmentWorktree Worktree(char key) => new($"/worktrees/{key}", new string(key, 64), null, false, $"derp_{key}");

    private sealed class FakeDocker
    {
        public readonly List<string[]> Calls = [];
        public readonly Dictionary<string, Dictionary<string, string>> Volumes = [];
        private readonly Dictionary<string, Container> containers = [];
        private int nextPort = 49000;
        public bool SimulateCreateRace { get; init; }
        public string? OverrideContainerOwner { get; set; }
        public string Context { get; init; } = "unix:///local.sock";
        public bool DaemonAvailable { get; init; } = true;
        private sealed record Container(string Name, string Volume, string? RequestedPort, Dictionary<string, string> Labels)
        {
            public string Id => "id-of-" + Name;
            public int? Port { get; set; }
            public string Status { get; set; } = "created";
        }

        public void AddLegacyContainer() => containers.Add("derp-postgres", new("derp-postgres", "derp_derp_postgres_data", "54329",
            new() { ["com.docker.compose.project"] = "derp", ["com.docker.compose.service"] = "postgres" }));

        public DockerResult Run(string[] args)
        {
            Calls.Add(args);
            switch (args)
            {
                case ["context", "inspect", ..]: return new(0, Context);
                case ["info", ..]: return new(DaemonAvailable ? 0 : 1, "fake version");
                case ["image", "inspect", ..]: return new(0, "[]");
                case ["volume", "ls", ..]: return new(0, string.Join('\n', Volumes.Keys.Where(k => Matches(args, k))));
                case ["volume", "inspect", var volumeName]:
                    return Json(new { Name = volumeName, Labels = Volumes[volumeName], Driver = "local" });
                case ["volume", "create", .., var createdVolume]:
                    Volumes.TryAdd(createdVolume, Labels(args));
                    return new(0, createdVolume);
                case ["volume", "rm", var removedVolume]:
                    Volumes.Remove(removedVolume);
                    return new(0, removedVolume);
                case ["container", "ls", ..]:
                    return new(0, string.Join('\n', containers.Values.Where(c => Matches(args, c.Name)).Select(c => c.Id)));
                case ["container", "create", "--name", var name, ..]:
                    var port = args[Array.IndexOf(args, "--publish") + 1].Split(':')[1];
                    var mount = args[Array.IndexOf(args, "--mount") + 1].Split(',')[1]["source=".Length..];
                    var container = new Container(name, mount, port, Labels(args));
                    containers.Add(name, container);
                    return new(SimulateCreateRace ? 1 : 0, container.Id);
                case ["container", "inspect", var id]: return Inspect(Lookup(id));
                case ["container", "start", var id]:
                    var starting = Lookup(id);
                    starting.Port = int.TryParse(starting.RequestedPort, out var fixedPort) ? fixedPort : ++nextPort;
                    starting.Status = "running";
                    return new(0, id);
                case ["container", "stop", var id]:
                    var stopping = Lookup(id);
                    stopping.Port = null;
                    stopping.Status = "exited";
                    return new(0, id);
                case ["container", "rm", var id]:
                    containers.Remove(Lookup(id).Name);
                    return new(0, id);
                default: throw new AssertionException("Unrecognized fake Docker command: " + string.Join(' ', args.Take(2)));
            }
        }

        private Container Lookup(string id) => containers.Values.Single(c => c.Id == id);
        private DockerResult Inspect(Container container)
        {
            var labels = new Dictionary<string, string>(container.Labels);
            if (OverrideContainerOwner is not null) labels["derp.instance"] = OverrideContainerOwner;
            var legacy = container.Name == "derp-postgres";
            return Json(new
            {
                container.Id,
                Name = "/" + container.Name,
                Config = new { Image = DevelopmentDocker.Image, Labels = labels },
                State = new { container.Status, Health = new { Status = "healthy" } },
                Mounts = new[] { new { Type = "volume", Name = container.Volume, Destination = "/var/lib/postgresql" } },
                HostConfig = new { PortBindings = new Dictionary<string, object> { ["5432/tcp"] = new[] { new { HostIp = legacy ? "" : "127.0.0.1", HostPort = container.RequestedPort } } } },
                NetworkSettings = new { Ports = new Dictionary<string, object?> { ["5432/tcp"] = container.Port is null ? null : new[] { new { HostIp = legacy ? "0.0.0.0" : "127.0.0.1", HostPort = container.Port.ToString() } } } }
            });
        }
        private static DockerResult Json(object value) => new(0, JsonSerializer.Serialize(new[] { value }));
        private static bool Matches(string[] args, string name) => args.FirstOrDefault(a => a.StartsWith("name=^", StringComparison.Ordinal)) is not { } filter
            || name == filter[6..^1].TrimStart('/');
        private static Dictionary<string, string> Labels(string[] args) => args.Select((a, i) => (a, i)).Where(p => p.a == "--label")
            .Select(p => args[p.i + 1].Split('=')).ToDictionary(p => p[0], p => p[1]);
    }
}
