using System.CommandLine;
using DERP.OrderToCash;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void AddAllocationCommands(Command orders, SalesCliOptions options)
    {
        foreach (var verb in new[] { "allocations", "allocate", "preview-allocate", "release", "allocate-and-ship", "preview-allocate-and-ship" })
        {
            var order = new Argument<Guid>("order-id");
            var commandId = CallerId();
            var file = Required("--file", verb == "release" ? "JSON array of grantId/quantity rows." : "JSON array of orderLineId/warehouse/bin/quantity; omitted bin uses the designated default.");
            var reason = Required("--reason", "Explicit allocation release reason.");
            var date = Required("--date", "Shipment date, yyyy-MM-dd.");
            var command = new Command(verb, "Manual physical bin allocations; allocation does not move stock.") { order };
            var preview = verb.StartsWith("preview-", StringComparison.Ordinal);
            if (verb != "allocations") command.Options.Add(file);
            if (!preview && verb != "allocations") command.Options.Add(commandId);
            if (verb == "release") command.Options.Add(reason);
            if (verb.EndsWith("ship", StringComparison.Ordinal)) command.Options.Add(date);
            BindSales(command, options, !preview && verb != "allocations", async (s, p, ct) =>
            {
                var id = Nonempty(p.GetValue(order));
                if (verb == "allocations") return new(await s.Workflow.OrderAllocations(id, ct));
                if (verb == "release")
                    return new(await s.Workflow.ReleaseOrderStock(Nonempty(p.GetValue(commandId)), id,
                        await SelectionInput<AllocationRelease>(p.GetValue(file)!, ct), p.GetValue(reason)!, ct));
                var lines = await ShipmentLines(s, p.GetValue(file)!, ct);
                if (verb == "preview-allocate") return PreviewResult(await s.Workflow.ExplainAllocation(id, lines, ct));
                if (verb == "preview-allocate-and-ship")
                    return PreviewResult(await s.Workflow.ExplainAllocateAndShip(id, Date(p.GetValue(date)!), lines, ct));
                if (verb == "allocate-and-ship")
                    return new(await s.Workflow.AllocateAndShipOrder(Nonempty(p.GetValue(commandId)), id, Date(p.GetValue(date)!), lines, ct));
                return new(await s.Workflow.AllocateOrderStock(Nonempty(p.GetValue(commandId)), id, lines, ct));
            });
            orders.Subcommands.Add(command);
        }
    }
}
