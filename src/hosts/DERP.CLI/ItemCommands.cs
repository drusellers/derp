using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Items()
    {
        void BindCommand(Command command, bool writes,
            Func<InventoryDbContext, ParseResult, CancellationToken, Task<CommandResult>> action) =>
            Bind(command, writes, action, (services, configure) => services.AddDerpInventory(configure));

        var group = new Command("item", "Item master data; no document posting or balances.");
        group.Subcommands.Add(ItemMeasurements());
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var list = new Command("list", "List by number, with stable pagination.") { limit, offset };
        BindCommand(list, false, async (db, p, ct) => new(await ItemMasters(db).List(new(p.GetValue(limit), p.GetValue(offset)), ct)));
        group.Subcommands.Add(list);

        var lookup = new Argument<string>("number") { Description = "Public number, normalized to uppercase; not UUID." };
        var show = new Command("show", "Show master data and audit metadata.") { lookup };
        BindCommand(show, false, async (db, p, ct) => new(await ItemAsync(db, p.GetValue(lookup)!, ct)));
        group.Subcommands.Add(show);

        var number = new Option<string?>("--number") { Description = "Explicit public number; omitted means sequence-generated." };
        var name = Required("--name", "Item name.");
        var description = new Option<string?>("--description");
        var price = new Option<string?>("--standard-price") { Description = "Nonnegative price, up to four decimal places; not inventory cost." };
        var unit = new Option<string?>("--stocking-unit") { Description = "Immutable stocking unit; defaults to EA. Creation only." };
        var create = new Command("create", "Create a item; never creates transactions.") { number, name, description, price, unit };
        BindCommand(create, true, async (db, p, ct) => new(await ItemMasters(db).Create(new(
            Guid.NewGuid(), p.GetValue(name)!, p.GetValue(number), Amount(p.GetValue(price)), p.GetValue(description), p.GetValue(unit) ?? "EA"), ct)));
        group.Subcommands.Add(create);

        var currentKey = new Argument<string>("number");
        var newKey = new Option<string?>("--number") { Description = "New public number; UUID is retained. Old key is released." };
        var newName = new Option<string?>("--name");
        var newDescription = new Option<string?>("--description");
        var newPrice = new Option<string?>("--standard-price");
        var update = new Command("update", "Update supplied fields only; empty optional text clears it.") { currentKey, newKey, newName, newDescription, newPrice };
        BindCommand(update, true, async (db, p, ct) =>
        {
            var entity = await ItemAsync(db, p.GetValue(currentKey)!, ct);
            return new(await ItemMasters(db).Update(new(entity.Id, Number: Change(p.GetValue(newKey)), Name: Change(p.GetValue(newName)),
                Description: Change(p.GetValue(newDescription)), StandardPrice: p.GetValue(newPrice) is { } amount ? Amount(amount) : null), ct));
        });
        group.Subcommands.Add(update);

        return group;
    }

    private static Task<Item> ItemAsync(InventoryDbContext db, string key, CancellationToken ct) =>
        ItemMasters(db).GetByNumber(key, ct);
}
