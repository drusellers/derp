using System.Buffers.Binary;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DERP.Development;

public static class DevelopmentConfiguration
{
    public static void AddFiles(IConfigurationBuilder configuration, string environment, DevelopmentWorktree? worktree,
        bool reloadOnChange = false)
    {
        configuration.AddYamlFile("appsettings.yaml", optional: false, reloadOnChange);
        if (worktree is not null)
        {
            // The checked-in base file contains a historical checkout's connections. Do not
            // inherit either of them in a source checkout's Development environment.
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Derp"] = null,
                ["ConnectionStrings:DerpMonitoring"] = null
            });
        }
        configuration.AddYamlFile($"appsettings.{environment}.yaml", optional: true, reloadOnChange);
    }

    public static IConfigurationBuilder AddStartupOverrides(this IConfigurationBuilder configuration, string[] args) =>
        configuration.AddEnvironmentVariables("DOTNET_").AddEnvironmentVariables("ASPNETCORE_")
            .AddEnvironmentVariables().AddCommandLine(args);

    public static string? ResolveConnection(IConfiguration startup, DevelopmentWorktree? worktree) =>
        startup.GetConnectionString("Derp") ?? (worktree is null ? null : LocalConnection(worktree));

    public static string LocalConnection(DevelopmentWorktree worktree, DevelopmentDocker? docker = null)
    {
        docker ??= DevelopmentDocker.Local(worktree);
        var database = Environment.GetEnvironmentVariable("DERP_DB");
        if (!docker.DedicatedSelected) return worktree.LocalConnection(database);
        var dependency = docker.Status(dedicated: true);
        if (dependency is not { Status: "ready", Port: { } port })
            throw new InvalidOperationException("This worktree is configured for dedicated PostgreSQL, but it is not ready. Run derp dev start (or derp dev info for diagnostics).");
        return worktree.LocalConnection(database, port);
    }

    public static string? DatabaseName(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection)) return null;
        try
        {
            var parsed = new NpgsqlConnectionStringBuilder(connection);
            return string.IsNullOrEmpty(parsed.Database) ? parsed.Username : parsed.Database;
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Invalid DERP PostgreSQL connection string. Check the startup connection settings.");
        }
    }
}

public sealed record DevelopmentPorts(int Minimum, int Maximum, int Preferred, int? ExplicitPort, string? ConfiguredEndpoint)
{
    public const int DefaultMinimum = 10000;
    public const int DefaultMaximum = 19999;
    private const int MainPort = 5263;

    public bool UsesWorktreeBinding => ConfiguredEndpoint is null;

    public static DevelopmentPorts Resolve(DevelopmentWorktree worktree, IConfiguration configuration, bool operationalOnly = false)
    {
        string? endpoint = operationalOnly
            ? configuration["Runtime:OperationalHttp:Urls"] ?? "http://127.0.0.1:9090"
            : configuration["urls"];
        if (configuration.GetSection("Kestrel:Endpoints").GetChildren().Any()) endpoint = "Kestrel:Endpoints";
        else if (string.IsNullOrWhiteSpace(endpoint))
        {
            var http = configuration["http_ports"];
            var https = configuration["https_ports"];
            endpoint = !string.IsNullOrWhiteSpace(http) || !string.IsNullOrWhiteSpace(https)
                ? $"HTTP_PORTS={http}; HTTPS_PORTS={https}" : null;
        }

        // Native endpoints do not depend on, or validate, the worktree port settings.
        var minimum = endpoint is null ? configuration.GetValue("Development:PortMin", DefaultMinimum) : DefaultMinimum;
        var maximum = endpoint is null ? configuration.GetValue("Development:PortMax", DefaultMaximum) : DefaultMaximum;
        if (minimum < 1 || maximum > 65535 || maximum < minimum)
            throw new ArgumentException("Development:PortMin/PortMax must be an ordered range within 1–65535.");
        var preferred = worktree.IsMain && minimum == DefaultMinimum && maximum == DefaultMaximum ? MainPort
            : PreferredPort(worktree.Root, minimum, maximum);
        var explicitPort = endpoint is null ? configuration.GetValue<int?>("Development:Port") : null;
        if (explicitPort is < 1 or > 65535)
            throw new ArgumentException("Development:Port must be within 1–65535.");
        return new(minimum, maximum, preferred, explicitPort, endpoint);
    }

    public static int PreferredPort(string canonicalRoot, int minimum, int maximum) =>
        minimum + (int)(BinaryPrimitives.ReadUInt64BigEndian(DevelopmentWorktree.PathDigest(canonicalRoot)) % (uint)(maximum - minimum + 1));

    public IEnumerable<int> Candidates(int? assigned)
    {
        if (ExplicitPort is { } explicitPort)
        {
            yield return explicitPort;
            yield break;
        }
        if (assigned is { } saved && (saved == Preferred || saved >= Minimum && saved <= Maximum)) yield return saved;
        if (Preferred != assigned) yield return Preferred;
        var first = Preferred >= Minimum && Preferred <= Maximum ? Preferred : Minimum;
        for (var i = 0; i <= Maximum - Minimum; i++)
        {
            var port = Minimum + (first - Minimum + i) % (Maximum - Minimum + 1);
            if (port != assigned && port != Preferred) yield return port;
        }
    }
}
