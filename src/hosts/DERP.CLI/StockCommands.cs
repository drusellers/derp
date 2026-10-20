using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using DERP.Inventory;
using DERP.Locations;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Stock()
    {
        var group = new Command("stock", "Quantity-only inventory ledger. Posting is immediate, immutable and has no GL/valuation effects.");
        AddDecisionDiscovery(group, new[]
        {
            new ProcessOperation("Receipt", "Item/location", "Posted receipt", "Increase destination quantity", StockOperations.PostingGraph),
            new ProcessOperation("Issue", "Item/location", "Posted issue", "Decrease source quantity", StockOperations.PostingGraph),
            new ProcessOperation("Adjustment", "Item/location", "Posted adjustment", "Apply a signed delta, not a replacement count", StockOperations.PostingGraph),
            new ProcessOperation("Transfer", "Item/source/destination", "One posted transfer", "Move quantity atomically without changing total stock", StockOperations.PostingGraph)
        }, (operation, version) =>
        {
            if (operation != StockOperations.PostingGraph.Id && !Enum.GetNames<StockMovementKind>().Contains(operation))
                throw new ArgumentException("Unknown stock graph. Use StockPosting or a stock operation name; all share this graph.");
            if (version is not null && version != StockOperations.PostingGraph.Version)
                throw new ArgumentException("Unknown stock graph version.");
            return StockOperations.PostingGraph;
        });

        var balanceItem = Required("--item", "Item public number.");
        var balanceLocation = Required("--location", "Location public code, including inactive locations.");
        var balance = new Command("on-hand", "Current posted quantity across ALL business dates; not as-of availability or available-to-promise.") { balanceItem, balanceLocation };
        BindStock(balance, false, async (s, p, ct) =>
        {
            var item = await s.Item(p.GetValue(balanceItem)!, ct);
            var location = await s.Location(p.GetValue(balanceLocation)!, ct);
            return new(new
            {
                itemId = item.Id, itemNumber = item.Number, locationId = location.Id, locationCode = location.Code,
                item.StockingUnit, onHand = await s.Workflow.OnHand(item.Id, location.Id, ct)
            });
        });
        group.Subcommands.Add(balance);
        group.Subcommands.Add(StockMovements());

        foreach (var kind in new[] { StockMovementKind.Receipt, StockMovementKind.Issue, StockMovementKind.Adjustment, StockMovementKind.Transfer })
        foreach (var preview in new[] { false, true })
        {
            var verb = kind switch { StockMovementKind.Receipt => "receive", StockMovementKind.Issue => "issue", StockMovementKind.Adjustment => "adjust", _ => "transfer" };
            var id = CallerId();
            var itemNumber = Required("--item", "Item public number; quantity uses its immutable stocking unit.");
            var locationCode = Required("--location", "Location public code.");
            var source = Required("--from", "Source location public code.");
            var destination = Required("--to", "Destination location public code.");
            var quantity = Required(kind == StockMovementKind.Adjustment ? "--delta" : "--quantity",
                kind == StockMovementKind.Adjustment ? "Signed nonzero change, NOT a replacement count; up to four decimal places." : "Positive quantity; up to four decimal places.");
            var date = Required("--date", "Movement business date, yyyy-MM-dd; does not reconstruct historical availability.");
            var reason = Required("--reason", "Required reason, up to 200 trimmed characters.");
            var command = new Command(preview ? "preview-" + verb : verb,
                preview ? "Advisory current evaluation; writes/reserves nothing, but takes the domain's short-lived item/location locks."
                    : "Immediately post one immutable quantity movement and its decision evidence; no accounting effect.") { itemNumber, quantity, date, reason };
            if (kind == StockMovementKind.Transfer) { command.Options.Add(source); command.Options.Add(destination); }
            else command.Options.Add(locationCode);
            if (!preview) command.Options.Add(id);
            BindStock(command, !preview, async (s, p, ct) =>
            {
                var item = await s.Item(p.GetValue(itemNumber)!, ct);
                Guid? from = null;
                Guid? to = null;
                if (kind == StockMovementKind.Transfer)
                {
                    from = (await s.Location(p.GetValue(source)!, ct)).Id;
                    to = (await s.Location(p.GetValue(destination)!, ct)).Id;
                }
                else
                {
                    var location = await s.Location(p.GetValue(locationCode)!, ct);
                    if (kind == StockMovementKind.Issue) from = location.Id; else to = location.Id;
                }
                // Explain requires a canonical request ID, but does not replay or persist it.
                var request = new StockRequest(preview ? Guid.NewGuid() : Nonempty(p.GetValue(id)), kind, item.Id,
                    from, to, Amount(p.GetValue(quantity)), Date(p.GetValue(date)!), p.GetValue(reason)!);
                if (!preview) return new(await s.Workflow.Post(request, ct));
                var result = await s.Workflow.Explain(request, ct);
                return new(result, result.Evaluation.Outcome == "posted" ? 0 : 2);
            });
            group.Subcommands.Add(command);
        }
        return group;
    }

    private Command StockMovements()
    {
        var group = new Command("movement", "Posted movement inquiry and retained evidence; never edits or re-evaluates history.");
        var item = new Option<string?>("--item");
        var location = new Option<string?>("--location") { Description = "Either source or destination location." };
        var kind = new Option<StockMovementKind?>("--kind");
        var from = new Option<string?>("--from") { Description = "Inclusive movement business date, yyyy-MM-dd." };
        var to = new Option<string?>("--to") { Description = "Inclusive movement business date, yyyy-MM-dd." };
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var list = new Command("list", "List by movement date/UUID; date filters select documents, not an as-of balance.") { item, location, kind, from, to, limit, offset };
        BindStock(list, false, async (s, p, ct) =>
        {
            var size = Page(p, limit, offset);
            DateOnly? start = p.GetValue(from) is { } first ? Date(first) : null;
            DateOnly? end = p.GetValue(to) is { } last ? Date(last) : null;
            if (start > end) throw new ArgumentException("From date must be on/before to date.");
            var query = s.Db.Movements.AsNoTracking().AsQueryable();
            if (p.GetValue(item) is { } number)
            {
                var id = (await s.Item(number, ct)).Id;
                query = query.Where(m => m.ItemId == id);
            }
            if (p.GetValue(location) is { } code)
            {
                var id = (await s.Location(code, ct)).Id;
                query = query.Where(m => m.SourceLocationId == id || m.DestinationLocationId == id);
            }
            if (p.GetValue(kind) is { } type) query = query.Where(m => m.Kind == type);
            if (start is not null) query = query.Where(m => m.MovementDate >= start);
            if (end is not null) query = query.Where(m => m.MovementDate <= end);
            return new(await query.OrderBy(m => m.MovementDate).ThenBy(m => m.Id).Skip(p.GetValue(offset)).Take(size)
                .Select(m => new { m.Id, m.Kind, m.ItemId, m.SourceLocationId, m.DestinationLocationId, m.Quantity, m.StockingUnit,
                    m.MovementDate, m.Reason, m.CreatedAt, m.CreatedBy, m.DefinitionVersion }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);
        foreach (var verb in new[] { "show", "evidence" })
        {
            var id = new Argument<Guid>("movement-id");
            var command = new Command(verb, verb == "show" ? "Show the immutable movement and raw evidence. UUID is also its command ID."
                : "Render retained JSON evidence, including the original decision trace and pre-movement balances.") { id };
            BindStock(command, false, async (s, p, ct) =>
            {
                var movement = await s.Workflow.History(Nonempty(p.GetValue(id)), ct)
                    ?? throw new KeyNotFoundException("Stock movement was not found.");
                return new(verb == "show" ? movement : JsonSerializer.Deserialize<JsonElement>(movement.Evidence));
            });
            group.Subcommands.Add(command);
        }
        return group;
    }

    private void BindStock(Command command, bool writes,
        Func<StockCliContext, ParseResult, CancellationToken, Task<CommandResult>> action)
    {
        BindHost(command, writes, async (connectionString, actorId, p, ct) =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICurrentActor>(new CliActor(actorId));
            void Configure(DerpDataOptions o) { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; }
            services.AddDerpInventory(Configure);
            services.AddDerpLocations(Configure);
            services.AddDerpStock(Configure);
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            await using var source = NpgsqlDataSource.Create(connectionString);
            var workflow = new StockOperations(source, new CliActor(actorId), TimeProvider.System, new TrustedLocalWorkflowAuthorizer());
            return await action(new StockCliContext(scope.ServiceProvider, workflow), p, ct);
        });
    }

    private sealed class StockCliContext(IServiceProvider services, StockOperations workflow)
    {
        public StockOperations Workflow => workflow;
        public StockDbContext Db => services.GetRequiredService<StockDbContext>();
        public async Task<Item> Item(string number, CancellationToken ct)
        {
            var key = DERP.Inventory.Item.NormalizeNumber(number);
            return await services.GetRequiredService<InventoryDbContext>().Items.AsNoTracking().SingleOrDefaultAsync(i => i.Number == key, ct)
                ?? throw new KeyNotFoundException("Item was not found.");
        }
        public async Task<Location> Location(string code, CancellationToken ct)
        {
            var key = DERP.Locations.Location.NormalizeCode(code);
            return await services.GetRequiredService<LocationsDbContext>().Locations.AsNoTracking().SingleOrDefaultAsync(l => l.Code == key, ct)
                ?? throw new KeyNotFoundException("Location was not found.");
        }
    }
}
