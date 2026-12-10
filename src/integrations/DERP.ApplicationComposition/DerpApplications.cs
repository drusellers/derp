using DERP.Abstractions.Modules;

namespace DERP.ApplicationComposition;

/// <summary>Documentation inventory of composition roots, separate from business module definitions.</summary>
public static class DerpApplications
{
    public static IReadOnlyList<ApplicationDefinition> All { get; } = Array.AsReadOnly<ApplicationDefinition>(
    [
        new("cli", "DERP.CLI", "Command-line host for shared business operations, setup and inspection."),
        new("migrations", "DERP.Migrations", "Standalone deployment host for module-owned EF Core database migrations."),
        new("host", "DERP.Host", "Unified runtime host: ui, api, scheduler and events roles; background-only deployments have no public HTTP listener.")
    ]);
}
