using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command WarehouseBins()
    {
        var group = new Command("bin", "Warehouse-scoped bin maintenance. Never moves stock.");
        foreach (var verb in new[] { "list", "show", "create", "update", "default" })
        {
            var warehouse = Required("--warehouse", "Owning warehouse code.");
            var code = new Argument<string>("code");
            var version = CallerId("--warehouse-version");
            var binVersion = CallerId("--version");
            var name = new Option<string?>("--name") { Required = verb == "create" };
            var newCode = new Option<string?>("--code");
            var active = new Option<bool?>("--active");
            var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
            var command = new Command(verb, verb == "default" ? "Choose an active owned default bin; does not move stock." : verb + " warehouse bins.") { warehouse };
            if (verb == "list") command.Options.Add(limit); else command.Arguments.Add(code);
            if (verb is "create" or "update" or "default") command.Options.Add(version);
            if (verb is "create" or "update") command.Options.Add(name);
            if (verb == "update") { command.Options.Add(binVersion); command.Options.Add(newCode); command.Options.Add(active); }
            Bind<WarehouseDbContext>(command, verb is "create" or "update" or "default", async (db, p, ct) =>
            {
                var parent = await WarehouseAsync(db, p.GetValue(warehouse)!, ct);
                var operations = new WarehouseOperations(db, new TrustedLocalWorkflowAuthorizer());
                if (verb == "list")
                {
                    if (p.GetValue(limit) is < 1 or > 1000) throw new ArgumentException("Limit must be 1–1000.");
                    return new(await db.Bins.AsNoTracking().Where(b => b.WarehouseId == parent.Id).OrderBy(b => b.Code).Take(p.GetValue(limit))
                        .Select(b => new { b.Id, b.WarehouseId, b.Code, b.Name, b.IsActive, b.Version, IsDefault = b.Id == parent.DefaultBinId }).ToListAsync(ct));
                }
                if (verb == "create")
                    return new(await operations.AddBin(parent.Id, Nonempty(p.GetValue(version)), p.GetValue(code)!, p.GetValue(name) ?? "", ct));
                var id = await BinAsync(db, parent.Id, p.GetValue(code)!, ct);
                var bin = await db.Bins.SingleAsync(b => b.Id == id, ct);
                if (verb == "show") return new(bin);
                if (verb == "default")
                {
                    await operations.ChangeDefaultBin(parent.Id, Nonempty(p.GetValue(version)), id, ct);
                    return new(await db.Warehouses.SingleAsync(w => w.Id == parent.Id, ct));
                }
                if (p.GetValue(name) is null && p.GetValue(newCode) is null && p.GetValue(active) is null)
                    throw new ArgumentException("Supply --name, --code or --active.");
                await operations.EditBin(parent.Id, Nonempty(p.GetValue(version)), id, Nonempty(p.GetValue(binVersion)),
                    p.GetValue(newCode) ?? bin.Code, p.GetValue(name) ?? bin.Name, p.GetValue(active) ?? bin.IsActive, ct);
                return new(await db.Bins.SingleAsync(b => b.Id == id, ct));
            }, (services, configure) => services.AddDerpWarehouse(configure));
            group.Subcommands.Add(command);
        }
        return group;
    }
}
