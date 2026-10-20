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
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var list = new Command("list", "List by number, with stable pagination.") { limit, offset };
        BindCommand(list, false, async (db, p, ct) =>
        {
            var pageSize = p.GetValue(limit);
            var skip = p.GetValue(offset);
            if (pageSize is < 1 or > 1000 || skip < 0)
                throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
            var query = db.Items.AsNoTracking().AsQueryable();
            return new(await query.OrderBy(e => e.Number).ThenBy(e => e.Id).Skip(skip).Take(pageSize)
                .Select(e => new { e.Id, e.Number, e.Name, e.Description, e.StandardPrice, e.StockingUnit }).ToListAsync(ct));
        });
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
        BindCommand(create, true, async (db, p, ct) =>
        {
            var entity = new Item(p.GetValue(name)!, Amount(p.GetValue(price)), p.GetValue(description), p.GetValue(unit) ?? "EA");
            if (p.GetValue(number) is { } explicitKey) entity.ChangeNumber(explicitKey);
            db.Items.Add(entity);
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
        group.Subcommands.Add(create);

        var currentKey = new Argument<string>("number");
        var newKey = new Option<string?>("--number") { Description = "New public number; UUID is retained. Old key is released." };
        var newName = new Option<string?>("--name");
        var newDescription = new Option<string?>("--description");
        var newPrice = new Option<string?>("--standard-price");
        var update = new Command("update", "Update supplied fields only; empty optional text clears it.") { currentKey, newKey, newName, newDescription, newPrice };
        BindCommand(update, true, async (db, p, ct) =>
        {
            if (p.GetValue(newKey) is null && p.GetValue(newName) is null && p.GetValue(newDescription) is null && p.GetValue(newPrice) is null)
                throw new ArgumentException("Supply at least one field to update.");
            var entity = await ItemAsync(db, p.GetValue(currentKey)!, ct);
            if (p.GetValue(newKey) is { } keyValue) entity.ChangeNumber(keyValue);
            if (p.GetValue(newName) is { } nameValue) entity.Rename(nameValue);
            if (p.GetValue(newDescription) is { } text) entity.ChangeDescription(text);
            if (p.GetValue(newPrice) is { } amount) entity.ChangeStandardPrice(Amount(amount));
            await db.SaveChangesAsync(ct);
            return new(entity);
        });
        group.Subcommands.Add(update);

        return group;
    }

    private static async Task<Item> ItemAsync(InventoryDbContext db, string key, CancellationToken ct)
    {
        var normalized = Item.NormalizeNumber(key);
        return await db.Items.Include(e => e.MeasurementProfiles).SingleOrDefaultAsync(e => e.Number == normalized, ct)
            ?? throw new KeyNotFoundException($"Item '{normalized}' was not found.");
    }
}
