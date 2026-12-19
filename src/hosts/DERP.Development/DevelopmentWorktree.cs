using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace DERP.Development;

public sealed record DevelopmentWorktree(string Root, string Identity, string? Branch, bool IsMain, string DefaultDatabase)
{
    public const string HostDirectory = "src/hosts/DERP.Host";
    private static readonly string[] ReservedNames =
    [
        "derp_test", "derp_configuration_test", "derp_iam_test", "derp_gl_test", "derp_customers_test",
        "derp_vendors_test", "derp_inventory_test", "derp_locations_test", "derp_cli_test", "derp_stock_test",
        "derp_web_test", "derp_migrations_test"
    ];

    public static DevelopmentWorktree? Discover(string directory)
    {
        // Check for a checkout before invoking Git (published Development hosts needn't have Git).
        var root = new DirectoryInfo(Path.GetFullPath(directory));
        for (; root is not null; root = root.Parent)
            if (Directory.Exists(Path.Combine(root.FullName, ".git")) || File.Exists(Path.Combine(root.FullName, ".git")))
                break;
        if (root is null || !File.Exists(Path.Combine(root.FullName, HostDirectory, "DERP.Host.csproj"))) return null;

        // Git resolves the physical checkout independently of the invocation subdirectory.
        var canonical = Git(root.FullName, "rev-parse", "--show-toplevel").Output;
        var gitDir = Git(canonical, "rev-parse", "--absolute-git-dir").Output;
        var commonDir = Git(canonical, "rev-parse", "--path-format=absolute", "--git-common-dir").Output;
        var branch = Git(canonical, "symbolic-ref", "--quiet", "--short", "HEAD");
        // Match scripts/local-db.sh: the slug is ASCII in the C locale, and Git hashes the
        // path as a blob (respecting the repository's object format), not as raw SHA-256.
        var slug = new string(Encoding.UTF8.GetBytes(Path.GetFileName(canonical)).Take(20).Select(b => b switch
        {
            >= (byte)'A' and <= (byte)'Z' => (char)(b + ('a' - 'A')),
            >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'_' => (char)b,
            _ => '_'
        }).ToArray());
        var blob = GitCore(canonical, ["hash-object", "--stdin"], canonical).Output;
        return new(canonical, Convert.ToHexStringLower(PathDigest(canonical)), branch.ExitCode == 0 ? branch.Output : null,
            gitDir == commonDir, $"derp_{slug}_{blob[..10]}");
    }

    internal static byte[] PathDigest(string root) => SHA256.HashData(Encoding.UTF8.GetBytes(root));

    public string LocalConnection(string? databaseOverride, int? dedicatedPort = null)
    {
        var name = databaseOverride ?? DefaultDatabase;
        if (!name.StartsWith("derp_", StringComparison.Ordinal) || name.Length is < 6 or > 63 ||
            name.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_')) || ReservedNames.Contains(name))
            throw new ArgumentException("Invalid DERP_DB: use a non-reserved derp_ database name with lowercase ASCII letters, digits or underscores (max 63 bytes).");
        return dedicatedPort is { } port
            ? $"Host=127.0.0.1;Port={port};Database={name};Username=derp;Password=derp"
            : $"Host=localhost;Port={DevelopmentDocker.SharedPort};Database={name};Username=derp;Password=derp";
    }

    private static (int ExitCode, string Output) Git(string directory, params string[] args) => GitCore(directory, args, null);

    private static (int ExitCode, string Output) GitCore(string directory, string[] args, string? input)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardInput = input is not null,
            StandardInputEncoding = input is null ? null : new UTF8Encoding(false), UseShellExecute = false
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Git for development worktree discovery.");
        if (input is not null)
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        var output = process.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
        process.WaitForExit();
        if (process.ExitCode != 0 && !(args[0] == "symbolic-ref" && process.ExitCode == 1))
            throw new InvalidOperationException($"Git {args[0]} failed while discovering the DERP worktree at {directory}.");
        return (process.ExitCode, output);
    }
}
