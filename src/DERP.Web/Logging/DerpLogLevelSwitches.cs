using Serilog.Core;
using Serilog.Events;

namespace DERP.Web.Logging;

public sealed class DerpLogLevelSwitches
{
    public const string DefaultSource = "Default";

    private static readonly string[] DefaultOverrideSources =
    [
        "DERP",
        "Microsoft",
        "Microsoft.AspNetCore",
        "Microsoft.Hosting.Lifetime",
    ];

    private readonly Dictionary<string, LoggingLevelSwitch> switches = new(StringComparer.OrdinalIgnoreCase);

    public DerpLogLevelSwitches()
    {
        switches[DefaultSource] = new LoggingLevelSwitch(LogEventLevel.Information);
        switches["DERP"] = new LoggingLevelSwitch(LogEventLevel.Information);
        switches["Microsoft"] = new LoggingLevelSwitch(LogEventLevel.Warning);
        switches["Microsoft.AspNetCore"] = new LoggingLevelSwitch(LogEventLevel.Warning);
        switches["Microsoft.Hosting.Lifetime"] = new LoggingLevelSwitch(LogEventLevel.Information);
    }

    public LoggingLevelSwitch Default => switches[DefaultSource];

    public IReadOnlyList<LogLevelSwitchState> GetLevels() => switches
        .Select(pair => new LogLevelSwitchState(
            pair.Key,
            pair.Value.MinimumLevel,
            IsDefault: string.Equals(pair.Key, DefaultSource, StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(level => level.IsDefault)
        .ThenBy(level => level.Source, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public IReadOnlyList<LogLevelSwitchRegistration> GetOverrideRegistrations() => switches
        .Where(pair => !string.Equals(pair.Key, DefaultSource, StringComparison.OrdinalIgnoreCase))
        .Select(pair => new LogLevelSwitchRegistration(pair.Key, pair.Value))
        .OrderBy(registration => registration.Source, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public bool TrySetLevel(string? source, LogEventLevel level)
    {
        var normalizedSource = NormalizeSource(source);

        if (!switches.TryGetValue(normalizedSource, out var levelSwitch))
        {
            return false;
        }

        levelSwitch.MinimumLevel = level;
        return true;
    }

    public void ApplyConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        SetFromConfiguration(DefaultSource, configuration["Serilog:MinimumLevel:Default"]);

        foreach (var defaultOverrideSource in DefaultOverrideSources)
        {
            SetFromConfiguration(defaultOverrideSource, configuration[$"Serilog:MinimumLevel:Override:{defaultOverrideSource}"]);
        }

        foreach (var overrideSection in configuration.GetSection("Serilog:MinimumLevel:Override").GetChildren())
        {
            var source = NormalizeSource(overrideSection.Key);
            if (!switches.ContainsKey(source))
            {
                switches[source] = new LoggingLevelSwitch(LogEventLevel.Information);
            }

            SetFromConfiguration(source, overrideSection.Value);
        }
    }

    public static IReadOnlyList<string> ValidLevelNames { get; } = Enum.GetNames<LogEventLevel>();

    public static bool TryParseLevel(string? value, out LogEventLevel level)
    {
        level = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!ValidLevelNames.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return Enum.TryParse(value.Trim(), ignoreCase: true, out level);
    }

    public static string NormalizeSource(string? source) =>
        string.IsNullOrWhiteSpace(source) ? DefaultSource : source.Trim();

    private void SetFromConfiguration(string source, string? configuredLevel)
    {
        if (!TryParseLevel(configuredLevel, out var level))
        {
            return;
        }

        switches[NormalizeSource(source)].MinimumLevel = level;
    }
}

public sealed record LogLevelSwitchState(string Source, LogEventLevel Level, bool IsDefault);

public sealed record LogLevelSwitchRegistration(string Source, LoggingLevelSwitch Switch);
