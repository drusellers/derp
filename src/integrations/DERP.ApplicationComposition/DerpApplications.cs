using DERP.Abstractions.Modules;

namespace DERP.ApplicationComposition;

/// <summary>Documentation inventory of composition roots, separate from business module definitions.</summary>
public static class DerpApplications
{
    public static IReadOnlyList<ApplicationDefinition> All { get; } = Array.AsReadOnly<ApplicationDefinition>(
    [
        new("cli", "DERP.CLI", "Command-line host for shared business operations, setup and inspection."),
        new("migrations", "DERP.Migrations", "Standalone deployment host for module-owned EF Core database migrations."),
        new("worker", "DERP.Worker", "Worker: independent continuous host for the shared native PostgreSQL event consumer runtime; no HTTP or schema creation."),
        new("web", "DERP.Web", "ASP.NET Core host for the Razor Pages interface, opt-in MVC screens, JSON API and development MCP endpoint.")
    ]);
}
