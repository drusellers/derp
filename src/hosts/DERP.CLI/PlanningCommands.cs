using System.CommandLine;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Planning()
    {
        var group = new Command("planning", "Current planning and buyer-reviewed purchase proposals; no automatic buying.");
        var options = new PurchasingCliOptions();
        options.AddTo(group);
        var item = Required("--item", "Item public number.");
        var warehouse = Required("--warehouse", "Warehouse public code.");
        var date = Required("--date", "Planning date yyyy-MM-dd; not a historical as-of date.");
        var preview = new Command("shortages", "Read a current snapshot; inspect isComplete and issues before acting.") { item, warehouse, date };
        BindPurchasing(preview, options, false, async (s, p, ct) => new(await s.Planning.PreviewShortages(
            await s.Item(p.GetValue(item)!, ct), await s.WarehouseFacility(p.GetValue(warehouse)!, ct), Date(p.GetValue(date)!), ct)));
        group.Subcommands.Add(preview);
        AddInventoryPlanning(group, options);
        AddPurchaseProposals(group, options);
        return group;
    }

    private void AddPurchasingPlanning(Command group, Command orders, PurchasingCliOptions options)
    {
        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var line = CallerId("--line");
            var warehouse = Required("--warehouse", "Warehouse public code.");
            var date = Required("--expected-date", "Expected receipt date yyyy-MM-dd.");
            var command = new Command(preview ? "preview-schedule" : "schedule",
                "Maintain delivery expectations separately from commercial terms; no reservation.") { id, line, warehouse, date };
            if (!preview) command.Options.Add(commandId);
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var orderId = Nonempty(p.GetValue(id));
                var lineId = Nonempty(p.GetValue(line));
                var warehouseId = await s.WarehouseFacility(p.GetValue(warehouse)!, ct);
                var expected = Date(p.GetValue(date)!);
                return preview ? PreviewResult(await s.Workflow.ExplainPurchaseOrderLineSchedule(orderId, lineId, warehouseId, expected, ct))
                    : new(await s.Workflow.SchedulePurchaseOrderLine(Nonempty(p.GetValue(commandId)), orderId, lineId, warehouseId, expected, ct));
            });
            orders.Subcommands.Add(command);
        }
        var suppliers = new Command("supplier-item", "Vendor items, flat unit prices and calendar-day lead times.");
        foreach (var write in new[] { false, true })
        {
            var item = Required("--item", "Item public number.");
            var vendor = Required("--vendor", "Vendor public number.");
            var days = new Option<int>("--lead-time-days") { Required = true };
            var price = new Option<decimal>("--unit-price") { Required = true };
            var sku = Required("--vendor-item-number", "Vendor's item number (maximum 100 characters).");
            var preferred = new Option<bool>("--preferred");
            var version = new Option<Guid>("--version") { Required = true, Description = "Current link version, or empty UUID for a new link." };
            var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
            var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
            var command = new Command(write ? "set" : "list", write ? "Audited natural-key upsert." : "List supplier links, including inactive vendors.") { item };
            if (write) { command.Options.Add(vendor); command.Options.Add(days); command.Options.Add(price); command.Options.Add(sku); command.Options.Add(preferred); command.Options.Add(version); }
            else { command.Options.Add(limit); command.Options.Add(offset); }
            BindPurchasing(command, options, write, async (s, p, ct) =>
            {
                var itemId = await s.Item(p.GetValue(item)!, ct);
                if (write) return new(await s.Workflow.SetSupplierItem(await s.Vendor(p.GetValue(vendor)!, ct), itemId, p.GetValue(days),
                    p.GetValue(price), p.GetValue(sku)!, p.GetValue(preferred), p.GetValue(version), ct));
                var size = Page(p, limit, offset);
                return new(await s.Workflow.SupplierItems(itemId, size, p.GetValue(offset), ct));
            });
            suppliers.Subcommands.Add(command);
        }
        group.Subcommands.Add(suppliers);
    }
}
