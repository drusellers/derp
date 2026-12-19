using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace DERP.Development;

public sealed record DevelopmentListener(int ProcessId, long ProcessStartUtcTicks, string Identity,
    string? Database, int PreferredPort, int? ConfiguredPort, string? ConfiguredEndpoint, string[] ListeningUrls);

/// <summary>Worktree-local diagnostics, never used as proof a port can be bound.</summary>
public sealed class DevelopmentState(DevelopmentWorktree worktree)
{
    private readonly string directory = Path.Combine(worktree.Root, ".derp-dev");

    public int? AssignedPort => int.TryParse(Read(Path.Combine(directory, "port")), NumberStyles.None,
        CultureInfo.InvariantCulture, out var port) ? port : null;

    public string Publish(string? database, DevelopmentPorts ports, string[] urls, int? automaticPort)
    {
        using var process = Process.GetCurrentProcess();
        var listener = new DevelopmentListener(process.Id, process.StartTime.ToUniversalTime().Ticks,
            worktree.Identity, database, ports.Preferred, ports.ExplicitPort, ports.ConfiguredEndpoint, urls);
        Directory.CreateDirectory(directory);
        if (automaticPort is { } port) WriteAtomic(Path.Combine(directory, "port"), port.ToString(CultureInfo.InvariantCulture));
        var path = Path.Combine(directory, $"listener-{listener.ProcessId}.json");
        WriteAtomic(path, JsonSerializer.Serialize(listener));
        return path;
    }

    public IReadOnlyList<DevelopmentListener> Listeners()
    {
        if (!Directory.Exists(directory)) return [];
        var listeners = new List<DevelopmentListener>();
        foreach (var path in Directory.EnumerateFiles(directory, "listener-*.json"))
        {
            try
            {
                if (Read(path) is { } json && JsonSerializer.Deserialize<DevelopmentListener>(json) is { } entry &&
                    entry.Identity == worktree.Identity && entry.ListeningUrls is { Length: > 0 } && IsAlive(entry))
                    listeners.Add(entry);
            }
            catch (JsonException) { /* Ignore unusable diagnostic state. */ }
        }
        return listeners.OrderByDescending(s => s.ProcessStartUtcTicks).ToArray();
    }

    private static bool IsAlive(DevelopmentListener entry)
    {
        try
        {
            using var process = Process.GetProcessById(entry.ProcessId);
            return process.StartTime.ToUniversalTime().Ticks == entry.ProcessStartUtcTicks && !process.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string? Read(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return null; }
    }

    private static void WriteAtomic(string path, string value)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, value);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
