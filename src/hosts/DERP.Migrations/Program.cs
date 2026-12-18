using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

if (args.Length == 0 || args[0] is not ("script" or "update" or "manifest") || args.Length > (args[0] == "update" ? 1 : 2))
{
    Console.WriteLine("Usage: dotnet run --project src/hosts/DERP.Migrations -- script [output-directory]");
    Console.WriteLine("       dotnet run --project src/hosts/DERP.Migrations -- update");
    Console.WriteLine("       dotnet run --project src/hosts/DERP.Migrations -- manifest [output-file]");
    Console.WriteLine("update requires ConnectionStrings__Derp; script does not connect to PostgreSQL.");
    return args.Length == 0 ? 0 : 1;
}

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Derp");
if (args[0] == "update" && string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Set ConnectionStrings__Derp explicitly before applying migrations. Use a new database, not an EnsureCreated test database.");
    return 1;
}

var contexts = ModuleContexts.CreateAll(connectionString);
try
{
    if (args[0] == "manifest")
    {
        var manifest = MigrationManifest.Export(contexts);
        if (args.Length == 2) await File.WriteAllTextAsync(args[1], manifest);
        else Console.Write(manifest);
    }
    else if (args[0] == "script")
    {
        var directory = Path.GetFullPath(args.Length == 2 ? args[1] : "artifacts/migrations");
        Directory.CreateDirectory(directory);
        var scripts = new List<string> { WarehouseBaselineGuard.Sql, FinancialBaselineGuard.Sql };
        foreach (var context in contexts)
        {
            var sql = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
            var name = context.GetType().Name;
            await File.WriteAllTextAsync(Path.Combine(directory, name + ".sql"), sql);
            scripts.Add("-- " + name + Environment.NewLine + sql);
        }
        await File.WriteAllTextAsync(Path.Combine(directory, "all.sql"), string.Join(Environment.NewLine, scripts));
        Console.WriteLine($"SQL written to {directory} (no database changes).");
    }
    else
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        Console.WriteLine($"Applying migrations to {target.Host}:{target.Port}/{target.Database}");
        if (await contexts[0].Database.CanConnectAsync())
        {
            await contexts[0].Database.ExecuteSqlRawAsync(WarehouseBaselineGuard.Sql);
            await contexts[0].Database.ExecuteSqlRawAsync(FinancialBaselineGuard.Sql);
        }
        // Each module is independently transactional; a failure stops later modules.
        foreach (var context in contexts)
        {
            Console.WriteLine(context.GetType().Name);
            await context.Database.MigrateAsync();
        }
        Console.WriteLine("All modules are up to date.");
    }
    return 0;
}
finally
{
    foreach (var context in contexts)
        await context.DisposeAsync();
}
