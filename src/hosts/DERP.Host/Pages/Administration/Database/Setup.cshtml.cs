using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Administration.Database;

public sealed class SetupModel : PageModel
{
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
