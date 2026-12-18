using DERP.Abstractions;
using DERP.DatabaseAdministration;
using DERP.Web.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace DERP.Web.Pages.Administration.Database;

public sealed class SetupModel(IOperationAuthorizer authorizer, DatabaseSetupProbe probe, NpgsqlDataSource runtime) : PageModel
{
    public bool CanOpenOverview { get; private set; }
    public DatabaseSetupSnapshot? Snapshot { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        CanOpenOverview = await authorizer.IsAllowed(DatabasePermissions.Health, Guid.Empty, ct);
        if (User.Identity?.IsAuthenticated == true && AuthRequestGate.LocalSetup(HttpContext))
            Snapshot = await probe.Check(runtime, ct);
    }

    public sealed record StepStatus(bool Done, string Message);

    public StepStatus LoginStatus => Snapshot?.Facts switch
    {
        { LoginReady: true } => new(true, "Monitoring login found with no elevated role flags."),
        { LoginReady: false } => new(false, "Monitoring login is missing, disabled, or has elevated role flags."),
        _ => new(false, "Not checked — login metadata is unavailable.")
    };

    public StepStatus ExtensionStatus => Snapshot switch
    {
        { Facts.StatementsReady: true } => new(true, "pg_stat_statements is operational."),
        { Facts.StatementsInstalled: false } => new(false, "pg_stat_statements is not installed."),
        { Facts.StatementsInstalled: true, StatementsChecked: true } => new(false, "Installed, but statement tracking is not operational."),
        _ => new(false, "Not checked — statement tracking could not be verified.")
    };

    public StepStatus GrantsStatus => Snapshot?.Facts switch
    {
        { GrantsReady: true } => new(true, "Monitoring role can read statistics and existing EF migration history."),
        { GrantsReady: false } => new(false, "Monitoring grants or migration history are missing."),
        _ => new(false, "Not checked — grant metadata is unavailable.")
    };

    public StepStatus ConnectionStatus => Snapshot switch
    {
        { MonitorConnected: true } => new(true, "The configured monitor connected."),
        { MonitorConfigured: true } => new(false, "The configured monitor could not connect."),
        { MonitorConfigured: false } => new(false, "No monitoring connection is configured on this host."),
        _ => new(false, "Not checked — monitoring connection checks are only shown on localhost.")
    };

    public bool ReadyForOverview => CanOpenOverview && Snapshot is { MonitorConnected: true, Facts.LoginReady: true, Facts.GrantsReady: true };

    public string ExtensionSql => Scripts.Extension;
    public string GrantsSql => Scripts.Grants;

    private static class Scripts
    {
        internal static readonly string Extension = Read("database-monitor-extension.sql");
        internal static readonly string Grants = Read("database-monitor-grants.sql");

        private static string Read(string script)
        {
            using var stream = typeof(SetupModel).Assembly.GetManifestResourceStream("DERP.Web." + script)
                ?? throw new InvalidOperationException("Missing database administration setup script.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().TrimEnd();
        }
    }
}
