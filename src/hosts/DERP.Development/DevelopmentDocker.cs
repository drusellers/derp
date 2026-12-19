using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace DERP.Development;

public sealed record DockerResult(int ExitCode, string Output);
public delegate DockerResult DockerCommand(string[] arguments);

public sealed record PostgresDependency(string Mode, string Ownership, string Name, string? Id, string Status,
    string? Host, int? Port, string Volume);

/// <summary>Local Docker resources only. Container mutations use the inspected immutable ID.</summary>
public sealed class DevelopmentDocker(DevelopmentWorktree worktree, DockerCommand run)
{
    public const string Image = "derp-postgres:18-pg-search-0.26.2";
    public const int SharedPort = 54329;
    private const string LegacyName = "derp-postgres";
    private const string LegacyVolume = "derp_derp_postgres_data";
    private const string ManagedSharedName = "derp-dev-postgres";
    private const string Data = "/var/lib/postgresql";
    private const string Binding = "5432/tcp";
    private const string OwnerKey = "derp.instance";
    private const string Shared = "shared";
    private string DedicatedName => $"derp-dev-postgres-{worktree.Identity}";
    private string ModeFile => Path.Combine(worktree.Root, ".derp-dev", "postgres-mode");
    public bool DedicatedSelected => Directory.Exists(Path.GetDirectoryName(ModeFile)) && File.Exists(ModeFile);

    public static DevelopmentDocker Local(DevelopmentWorktree worktree) => new(worktree, RunDocker);

    public void Select(bool dedicated)
    {
        if (!dedicated) { File.Delete(ModeFile); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(ModeFile)!);
        // The marker's presence, not its contents, selects dedicated mode. Never
        // cache an assigned Docker port: Docker may change it on each restart.
        using var marker = File.Open(ModeFile, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
    }

    public PostgresDependency Status(bool dedicated)
    {
        CheckDaemon();
        var dependency = Find(dedicated);
        if (dependency.Id is not null && dependency.Ownership != "shared-compose")
            VerifyVolume(dependency.Volume, dedicated ? worktree.Identity : Shared);
        return dependency;
    }

    public IReadOnlyList<PostgresDependency> List()
    {
        CheckDaemon();
        var result = new List<PostgresDependency>();
        foreach (var id in Lines(Require(["container", "ls", "--all", "--quiet", "--no-trunc", .. LabelFilters()], "list managed containers")))
        {
            var inspected = Inspect("container", id);
            if (inspected is not { } container) continue;
            var owner = Label(container.GetProperty("Config"), OwnerKey);
            if (owner is null || (owner != Shared && !IsIdentity(owner))) continue;
            var name = owner == Shared ? ManagedSharedName : $"derp-dev-postgres-{owner}";
            result.Add(Describe(container, name, name + "-data", owner));
        }
        if (FindContainer(LegacyName) is { } legacy)
            result.Add(Describe(legacy, LegacyName, LegacyVolume, Shared, legacy: true));
        return result;
    }

    public IReadOnlyList<string> ListVolumes()
    {
        CheckDaemon();
        return Lines(Require(["volume", "ls", "--quiet", .. LabelFilters()], "list managed volumes"));
    }

    public async Task<PostgresDependency> Start(bool dedicated, CancellationToken cancellationToken)
    {
        CheckDaemon();
        var dependency = Find(dedicated);
        if (dependency.Id is null)
        {
            if (!dedicated && FindVolume(dependency.Volume) is null && FindVolume(LegacyVolume) is not null)
                throw new InvalidOperationException("The legacy Compose volume exists without its container. Run mise run postgres to reattach it; DERP will not replace that database with an empty volume.");
            var owner = dedicated ? worktree.Identity : Shared;
            if (FindVolume(dependency.Volume) is null)
                Require(["volume", "create", .. LabelArguments(owner), dependency.Volume], "create PostgreSQL volume");
            VerifyVolume(dependency.Volume, owner);
            if (run(["image", "inspect", Image]).ExitCode != 0)
                Require(["build", "--tag", Image, Path.Combine(worktree.Root, "docker/postgres")], "build the repository's PostgreSQL image (check Docker build output by running docker build directly)");
            var created = run(CreateArguments(dependency.Name, dependency.Volume, owner));
            // Named creation is atomic in Docker; another caller may have won.
            dependency = Find(dedicated);
            if (dependency.Id is null)
                throw new InvalidOperationException($"Docker could not create {dependency.Name} (exit {created.ExitCode}). Inspect Docker and check for a conflicting container name.");
        }
        if (dependency.Ownership != "shared-compose") VerifyVolume(dependency.Volume, dedicated ? worktree.Identity : Shared);
        if (dependency.Status != "ready")
        {
            var started = run(["container", "start", dependency.Id!]);
            if (started.ExitCode != 0 && Find(dedicated).Port is null)
                throw new InvalidOperationException(dedicated ? $"Could not start {dependency.Name}. Check docker logs {dependency.Name}."
                    : $"Could not start {dependency.Name}. Check Docker logs and whether loopback port {SharedPort} is already in use.");
        }
        var timer = Stopwatch.StartNew();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            dependency = Find(dedicated);
            if (dependency.Status == "ready" && dependency.Port is not null) return dependency;
            if (dependency.Status is "unhealthy" or "exited" or "dead") break;
            await Task.Delay(500, cancellationToken);
        } while (timer.Elapsed < TimeSpan.FromSeconds(90));
        throw new InvalidOperationException($"PostgreSQL in {dependency.Name} did not become ready ({dependency.Status}). Check docker logs {dependency.Name}.");
    }

    public PostgresDependency Stop(bool dedicated)
    {
        if (!dedicated) throw new ArgumentException("DERP will not stop the shared PostgreSQL dependency. Select or explicitly target this worktree's dedicated dependency.");
        CheckDaemon();
        var dependency = Find(true);
        if (dependency.Id is not null)
        {
            VerifyVolume(dependency.Volume, worktree.Identity);
            if (dependency.Status is not ("created" or "exited" or "dead"))
                Require(["container", "stop", dependency.Id], $"stop {dependency.Name}");
        }
        return Find(true);
    }

    public PostgresDependency Clean(bool dedicated, bool confirmed)
    {
        if (!confirmed) throw new ArgumentException("dev clean requires --yes; it permanently deletes this worktree's dedicated PostgreSQL volume.");
        if (!dedicated) throw new ArgumentException("DERP will not remove shared resources. Explicitly target this worktree's dedicated dependency.");
        // Verify both resources before taking any destructive action.
        CheckDaemon();
        var dependency = Find(true);
        if (FindVolume(dependency.Volume) is not null) VerifyVolume(dependency.Volume, worktree.Identity);
        if (dependency.Id is { } id)
        {
            // Do not re-resolve the name between verification and stopping/removing it.
            if (dependency.Status is not ("created" or "exited" or "dead"))
                Require(["container", "stop", id], $"stop {dependency.Name}");
            Require(["container", "rm", id], $"remove {dependency.Name}");
        }
        if (FindVolume(dependency.Volume) is not null)
        {
            VerifyVolume(dependency.Volume, worktree.Identity);
            Require(["volume", "rm", dependency.Volume], $"remove {dependency.Volume} (check whether another container is using it)");
        }
        return Find(true);
    }

    private PostgresDependency Find(bool dedicated)
    {
        // Pin managed shared once it exists; don't switch databases if a legacy
        // Compose container is created later. A host port conflict must fail.
        var owner = dedicated ? worktree.Identity : Shared;
        var name = dedicated ? DedicatedName : ManagedSharedName;
        var volume = name + "-data";
        if (FindContainer(name) is { } container) return Describe(container, name, volume, owner);
        if (!dedicated && FindVolume(volume) is null && FindContainer(LegacyName) is { } legacy)
            return Describe(legacy, LegacyName, LegacyVolume, owner, legacy: true);
        return new(dedicated ? "dedicated" : Shared, dedicated ? "worktree" : "shared-managed", name, null, "missing", null, null, volume);
    }

    private PostgresDependency Describe(JsonElement container, string name, string volume, string owner, bool legacy = false)
    {
        var config = container.GetProperty("Config");
        var owned = legacy ? Label(config, "com.docker.compose.project") == "derp" && Label(config, "com.docker.compose.service") == "postgres"
            : HasLabels(config, owner);
        var mounted = container.GetProperty("Mounts").EnumerateArray().Any(m => Text(m, "Type") == "volume" && Text(m, "Name") == volume && Text(m, "Destination") == Data);
        if (Text(container, "Name") != "/" + name || Text(config, "Image") != Image || !owned || !mounted)
            throw new InvalidOperationException($"Container {name} does not match DERP's expected ownership, image or volume. Refusing to use or modify it.");
        var expectedHost = legacy ? null : "127.0.0.1";
        var declared = container.GetProperty("HostConfig").GetProperty("PortBindings");
        if (declared.ValueKind != JsonValueKind.Object || !declared.TryGetProperty(Binding, out var mapping) || mapping.ValueKind != JsonValueKind.Array ||
            mapping.GetArrayLength() != 1 || (expectedHost is not null && Text(mapping[0], "HostIp") != expectedHost) ||
            (owner == Shared && Text(mapping[0], "HostPort") != SharedPort.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            throw new InvalidOperationException($"Container {name} does not have the expected PostgreSQL port binding.");
        var state = container.GetProperty("State");
        var status = Text(state, "Status") ?? "unknown";
        int? port = null;
        if (status == "running")
        {
            if (state.TryGetProperty("Health", out var health)) status = Text(health, "Status") switch
            {
                "healthy" => "ready", "unhealthy" => "unhealthy", _ => "starting"
            };
            var ports = container.GetProperty("NetworkSettings").GetProperty("Ports");
            if (ports.ValueKind == JsonValueKind.Object && ports.TryGetProperty(Binding, out var bindings) && bindings.ValueKind == JsonValueKind.Array)
                foreach (var entry in bindings.EnumerateArray())
                    if ((Text(entry, "HostIp") is "127.0.0.1" || legacy && Text(entry, "HostIp") is "0.0.0.0") &&
                        int.TryParse(Text(entry, "HostPort"), out var value) && value is > 0 and <= 65535 &&
                        (owner != Shared || value == SharedPort)) port = value;
            if (port is null && status == "ready") status = "unpublished";
        }
        return new(owner == Shared ? Shared : "dedicated", legacy ? "shared-compose" : owner == Shared ? "shared-managed" :
            owner == worktree.Identity ? "worktree" : "other-worktree", name, Text(container, "Id"), status,
            port is null ? null : "127.0.0.1", port, volume);
    }

    private void VerifyVolume(string name, string owner)
    {
        if (FindVolume(name) is not { } volume || Text(volume, "Name") != name || !HasLabels(volume, owner) || Text(volume, "Driver") != "local")
            throw new InvalidOperationException($"Volume {name} does not have DERP's expected ownership. Refusing to use or modify it.");
    }

    private JsonElement? FindVolume(string name) => Lines(Require(["volume", "ls", "--quiet", "--filter", $"name=^{name}$"], "find PostgreSQL volume"))
        .Contains(name) ? Inspect("volume", name) : null;

    private JsonElement? FindContainer(string name)
    {
        var ids = Lines(Require(["container", "ls", "--all", "--quiet", "--no-trunc", "--filter", $"name=^/{name}$"], "find PostgreSQL container"));
        return ids.Length == 1 ? Inspect("container", ids[0]) : null;
    }

    private JsonElement? Inspect(string type, string id)
    {
        var result = run([type, "inspect", id]);
        if (result.ExitCode != 0) throw new InvalidOperationException($"Docker could not inspect the PostgreSQL {type}. Check Docker and retry if resources changed concurrently.");
        using var json = JsonDocument.Parse(result.Output);
        return json.RootElement.GetArrayLength() == 1 ? json.RootElement[0].Clone() : null;
    }

    private void CheckDaemon()
    {
        var configuredHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        if (!string.IsNullOrEmpty(configuredHost) && !IsLocal(configuredHost))
            throw new InvalidOperationException("DERP development provisioning needs a local Docker daemon (Unix socket or Windows named pipe), not DOCKER_HOST pointing elsewhere.");
        var context = Require(["context", "inspect", "--format", "{{.Endpoints.docker.Host}}"], "inspect the active Docker context").Trim();
        if (!IsLocal(context)) throw new InvalidOperationException("Select a local Docker context before using DERP development provisioning.");
        Require(["info", "--format", "{{.ServerVersion}}"], "contact the Docker daemon; start Docker and check your permissions");
    }

    private static bool IsLocal(string address) => address.StartsWith("unix:///", StringComparison.Ordinal) || address.StartsWith("npipe:////./pipe/", StringComparison.OrdinalIgnoreCase);
    private string Require(string[] args, string operation)
    {
        var result = run(args);
        if (result.ExitCode != 0) throw new InvalidOperationException($"Docker could not {operation} (exit {result.ExitCode}).");
        return result.Output;
    }

    private static string[] CreateArguments(string name, string volume, string owner) =>
        ["container", "create", "--name", name, .. LabelArguments(owner), "--env", "POSTGRES_DB=derp_test",
            "--env", "POSTGRES_USER=derp", "--env", "POSTGRES_PASSWORD=derp", "--publish", owner == Shared ? $"127.0.0.1:{SharedPort}:5432" : "127.0.0.1::5432",
            "--health-cmd", "pg_isready -h 127.0.0.1 -U derp -d derp_test", "--health-interval", "2s", "--health-timeout", "3s", "--health-retries", "30",
            "--mount", $"type=volume,source={volume},target={Data}", Image, "postgres", "-c", "shared_preload_libraries=pg_search,pg_stat_statements"];
    private static string[] LabelValues(string owner) => ["derp.managed=true", "derp.environment=development", $"{OwnerKey}={owner}", "derp.role=postgres"];
    private static IEnumerable<string> LabelArguments(string owner) => LabelValues(owner).SelectMany(label => new[] { "--label", label });
    private static IEnumerable<string> LabelFilters() => LabelValues(Shared).Where(l => !l.StartsWith(OwnerKey + "=", StringComparison.Ordinal))
        .SelectMany(label => new[] { "--filter", "label=" + label });
    private static bool HasLabels(JsonElement element, string owner) => LabelValues(owner).All(value =>
    {
        var pieces = value.Split('=');
        return Label(element, pieces[0]) == pieces[1];
    });
    private static string? Label(JsonElement element, string key) => element.TryGetProperty("Labels", out var labels) ? Text(labels, key) : null;
    private static string? Text(JsonElement element, string key) => element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool IsIdentity(string value) => value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static string[] Lines(string value) => value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static DockerResult RunDocker(string[] args)
    {
        using var process = new Process { StartInfo = new("docker") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        foreach (var arg in args) process.StartInfo.ArgumentList.Add(arg);
        try { process.Start(); }
        catch (Win32Exception) { throw new InvalidOperationException("Docker CLI could not be started. Install Docker and ensure docker is on PATH."); }
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(args[0] == "build" ? 600_000 : 15_000))
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("Timed out waiting for Docker. Check the daemon and retry.");
        }
        // Do not emit command lines or raw daemon diagnostics that may contain secrets.
        stderr.GetAwaiter().GetResult();
        return new(process.ExitCode, stdout.GetAwaiter().GetResult());
    }
}
