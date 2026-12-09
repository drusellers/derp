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
        BindCommand(list, false, async (db, p, ct) => new(await WarehouseMasters(db).List(
            new(p.GetValue(inactive), p.GetValue(limit), p.GetValue(offset)), ct)));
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
        BindCommand(create, true, async (db, p, ct) => new(await WarehouseMasters(db).Create(new(Guid.NewGuid(),
            p.GetValue(name)!, p.GetValue(number), p.GetValue(addressJson) is { } postal ? Address(postal) : null), ct)));
        group.Subcommands.Add(create);

        var currentKey = new Argument<string>("code");
        var newKey = new Option<string?>("--code") { Description = "New public code; UUID is retained. Old key is released." };
        var newName = new Option<string?>("--name");

        var update = new Command("update", "Update supplied fields only; empty optional text clears it.") { currentKey, newKey, newName, addressJson };
        BindCommand(update, true, async (db, p, ct) =>
        {
            var entity = await WarehouseAsync(db, p.GetValue(currentKey)!, ct);
            return new(await WarehouseMasters(db).Update(new(entity.Id, Code: Change(p.GetValue(newKey)),
                Name: Change(p.GetValue(newName)), Address: p.GetValue(addressJson) is { } postal ? new(true, Address(postal)) : default), ct));
        });
        group.Subcommands.Add(update);

        foreach (var verb in new[] { "activate", "deactivate" })
        {
            var keyArgument = new Argument<string>("code");
            var command = new Command(verb, $"{verb} a warehouse; retain history.") { keyArgument };
            BindCommand(command, true, async (db, p, ct) =>
            {
                var entity = await WarehouseAsync(db, p.GetValue(keyArgument)!, ct);
                return new(await WarehouseMasters(db).Update(new(entity.Id, IsActive: verb == "activate"), ct));
            });
            group.Subcommands.Add(command);
        }

        group.Subcommands.Add(WarehouseBins());
        return group;
    }

    private static Task<WarehouseFacility> WarehouseAsync(WarehouseDbContext db, string key, CancellationToken ct) =>
        WarehouseMasters(db).GetByCode(key, ct);
}
