using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace DERP.Migrations;

public static class MigrationManifest
{
    public static string Export(IEnumerable<DbContext> contexts)
    {
        var entries = contexts.Select(context => new
        {
            Schema = RelationalOptionsExtension.Extract(context.GetService<IDbContextOptions>()).MigrationsHistoryTableSchema,
            Context = context.GetType().Name,
            Module = context is SystemDbContext ? (string?)null : context.GetType().Assembly.GetName().Name,
            Expected = context.Database.GetMigrations().Order(StringComparer.Ordinal).ToArray()
        }).OrderBy(entry => entry.Schema, StringComparer.Ordinal);
        return JsonSerializer.Serialize(entries, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }) + "\n";
    }
}
