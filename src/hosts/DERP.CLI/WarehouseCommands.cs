using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Warehouses()
    {
        void BindCommand(Command command, bool writes,
            Func<WarehouseDbContext, ParseResult, CancellationToken, Task<CommandResult>> action) =>
            Bind(command, writes, action, (services, configure) => services.AddDerpWarehouse(configure));

        var group = new Command("warehouse", "Warehouse master data; no document posting or balances.");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var inactive = new Option<bool>("--inactive") { Description = "Include inactive records." };
        var list = new Command("list", "List by code, with stable pagination.") { limit, offset, inactive };
        BindCommand(list, false, async (db, p, ct) =>
        {
            var pageSize = p.GetValue(limit);
            var skip = p.GetValue(offset);
            if (pageSize is < 1 or > 1000 || skip < 0)
                throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
            var query = db.Warehouses.AsNoTracking().AsQueryable();
            if (!p.GetValue(inactive)) query = query.Where(e => e.IsActive);
            return new(await query.OrderBy(e => e.Code).ThenBy(e => e.Id).Skip(skip).Take(pageSize)
                .Select(e => new { e.Id, e.Code, e.Name, e.IsActive }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);

        var lookup = new Argument<string>("code") { Description = "Public code, normalized to uppercase; not UUID." };
        var show = new Command("show", "Show master data and audit metadata.") { lookup };
        BindCommand(show, false, async (db, p, ct) => new(await WarehouseAsync(db, p.GetValue(lookup)!, ct)));
        group.Subcommands.Add(show);

        var number = new Option<string?>("--code") { Description = "Explicit public code; omitted means sequence-generated." };
        var name = Required("--name", "Warehouse name.");

        var addressJson = new Option<string?>("--address-json") { Description = "Complete postal object, or null to clear." };
        static WarehouseAddressData? Address(string json) =>
            global::System.Text.Json.JsonSerializer.Deserialize<WarehouseAddressData>(json,
                new global::System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow });
        var create = new Command("create", "Create a warehouse; never creates transactions.") { number, name, addressJson };
        BindCommand(create, true, async (db, p, ct) =>
        {
            var entity = new WarehouseFacility(p.GetValue(name)!);
            if (p.GetValue(number) is { } explicitKey) entity.ChangeCode(explicitKey);
            if (p.GetValue(addressJson) is { } postal) entity.SetAddress(Address(postal));
            db.Warehouses.Add(entity);
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
        group.Subcommands.Add(create);

        var currentKey = new Argument<string>("code");
        var newKey = new Option<string?>("--code") { Description = "New public code; UUID is retained. Old key is released." };
        var newName = new Option<string?>("--name");

        var update = new Command("update", "Update supplied fields only; empty optional text clears it.") { currentKey, newKey, newName, addressJson };
        BindCommand(update, true, async (db, p, ct) =>
        {
            if (p.GetValue(newKey) is null && p.GetValue(newName) is null && p.GetValue(addressJson) is null)
                throw new ArgumentException("Supply at least one field to update.");
            var entity = await WarehouseAsync(db, p.GetValue(currentKey)!, ct);
            if (p.GetValue(newKey) is { } keyValue) entity.ChangeCode(keyValue);
            if (p.GetValue(newName) is { } nameValue) entity.Rename(nameValue);
            if (p.GetValue(addressJson) is { } postal) entity.SetAddress(Address(postal));
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
        group.Subcommands.Add(update);

        foreach (var verb in new[] { "activate", "deactivate" })
        {
            var keyArgument = new Argument<string>("code");
            var command = new Command(verb, $"{verb} a warehouse; retain history.") { keyArgument };
            BindCommand(command, true, async (db, p, ct) =>
            {
                var entity = await WarehouseAsync(db, p.GetValue(keyArgument)!, ct);
                if (verb == "activate") entity.Activate(); else entity.Deactivate();
                await db.SaveChangesAsync(ct);
                return new(entity);
            });
            group.Subcommands.Add(command);
        }

        group.Subcommands.Add(WarehouseBins());
        return group;
    }

    private static async Task<WarehouseFacility> WarehouseAsync(WarehouseDbContext db, string key, CancellationToken ct)
    {
        var normalized = WarehouseFacility.NormalizeCode(key);
        return await db.Warehouses.SingleOrDefaultAsync(e => e.Code == normalized, ct)
            ?? throw new KeyNotFoundException($"Warehouse '{normalized}' was not found.");
    }
}
