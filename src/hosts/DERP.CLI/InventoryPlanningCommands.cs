using System.CommandLine;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void AddInventoryPlanning(Command planning, PurchasingCliOptions options)
    {
        var item = new Option<string?>("--item") { Description = "Exact item number; omitted means all items." };
        var location = new Option<string?>("--location") { Description = "Exact location code; omitted means all locations." };
        var date = Required("--date", "Current snapshot planning date yyyy-MM-dd; not historical as-of.");
        var exceptions = new Option<bool>("--exceptions-only");
        var all = new Option<bool>("--show-all");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 };
        var offset = new Option<int>("--offset");
        var unassigned = new Option<int>("--unassigned-offset");
        var command = new Command("inventory", "Combined inventory and dated shortages across items/locations; no reservations.")
            { item, location, date, exceptions, all, limit, offset, unassigned };
        BindPurchasing(command, options, false, async (s,p,ct) => new(await s.Inventory.Read(new(
            p.GetValue(item) is { } number ? await s.Item(number,ct) : null,
            p.GetValue(location) is { } code ? await s.Location(code,ct) : null,
            Date(p.GetValue(date)!), p.GetValue(exceptions), p.GetValue(all), p.GetValue(limit),p.GetValue(offset),p.GetValue(unassigned)),ct)));
        planning.Subcommands.Add(command);
    }
}
