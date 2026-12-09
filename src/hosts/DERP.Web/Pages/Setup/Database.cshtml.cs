using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace DERP.Web.Pages.Setup;

public sealed class DatabaseModel(IDatabaseSchemaQuery schemas, ILogger<DatabaseModel> logger) : PageModel
{
    public IReadOnlyList<DatabaseSchemaCatalog.Group> Groups { get; private set; } = [];
    public bool Available { get; private set; }
    public int SchemaCount => Groups.Sum(g => g.Schemas.Count);

    public async Task OnGetAsync(CancellationToken ct)
    {
        try
        {
            Groups = DatabaseSchemaCatalog.Categorize(await schemas.Read(ct));
            Available = true;
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            logger.LogWarning(ex, "Could not read the PostgreSQL schema catalog for database documentation.");
        }
    }

    public bool HasTableReference(string schema) =>
        ErdCatalog.Current.Tables.Any(t => t.Name.StartsWith(schema + ".", StringComparison.Ordinal));
}
