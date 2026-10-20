using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Accounting;
using DERP.Configuration;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Locations;
using DERP.Payables;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private sealed class PurchasingCliOptions
    {
        public Option<string?> Environment { get; } = new("--environment") { Recursive = true, Description = "Database account-mapping environment; omitted means global." };
        public Option<string?> Inventory { get; } = new("--inventory-account") { Recursive = true };
        public Option<string?> Accrual { get; } = new("--rni-account") { Recursive = true };
        public Option<string?> Payables { get; } = new("--ap-account") { Recursive = true };
        public Option<string?> Cash { get; } = new("--cash-account") { Recursive = true };
        public void AddTo(Command group)
        {
            foreach (var option in new Option[] { Environment, Inventory, Accrual, Payables, Cash }) group.Options.Add(option);
        }
    }

    private void BindPurchasing(Command command, PurchasingCliOptions options, bool writes,
        Func<PurchasingCliContext, ParseResult, CancellationToken, Task<CommandResult>> action, bool accounts = false)
    {
        BindHost(command, writes, async (connectionString, actorId, parse, ct) =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICurrentActor>(new CliActor(actorId));
            void Configure(DerpDataOptions o) { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; }
            services.AddDerpConfiguration(Configure);
            services.AddDerpGl(Configure);
            services.AddDerpInventory(Configure);
            services.AddDerpLocations(Configure);
            services.AddDerpVendors(Configure);
            services.AddDerpPurchasing(Configure);
            services.AddDerpPayables(Configure);
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            await using var source = NpgsqlDataSource.Create(connectionString);
            var context = new PurchasingCliContext(scope.ServiceProvider);
            var mappings = accounts ? await context.Accounts(options, parse, ct) : new PurchasingAccounts(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);
            context.Workflow = new PurchasingAccounting(source, mappings, TimeProvider.System,
                new CliActor(actorId), new TrustedLocalPurchasingAuthorizer());
            return await action(context, parse, ct);
        });
    }

    // Explicit host policy: this executable already grants trusted direct-database administration.
    // An operator-supplied audit label is NOT an IAM identity or a permission grant.
    private sealed class TrustedLocalPurchasingAuthorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class PurchasingCliContext(IServiceProvider services)
    {
        public PurchasingAccounting Workflow { get; set; } = null!;
        public PurchasingDbContext Po => services.GetRequiredService<PurchasingDbContext>();
        public PayablesDbContext Ap => services.GetRequiredService<PayablesDbContext>();
        public async Task<PurchaseOrder> Order(Guid id, CancellationToken ct) =>
            await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Purchase order was not found.");
        public async Task<Invoice> Invoice(Guid id, CancellationToken ct) =>
            await Ap.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Vendor invoice was not found.");
        public async Task<Payment> Payment(Guid id, CancellationToken ct) =>
            await Ap.Payments.AsNoTracking().SingleOrDefaultAsync(i => i.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Vendor payment was not found.");
        public async Task<Guid> Vendor(string number, CancellationToken ct)
        {
            var key = DERP.Vendors.Vendor.NormalizeNumber(number);
            return (await services.GetRequiredService<VendorsDbContext>().Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Number == key, ct))?.Id
                ?? throw new KeyNotFoundException("Vendor was not found.");
        }
        public async Task<Guid> Item(string number, CancellationToken ct)
        {
            var key = DERP.Inventory.Item.NormalizeNumber(number);
            return (await services.GetRequiredService<InventoryDbContext>().Items.AsNoTracking().SingleOrDefaultAsync(i => i.Number == key, ct))?.Id
                ?? throw new KeyNotFoundException("Item was not found.");
        }
        public async Task<Guid> Location(string code, CancellationToken ct)
        {
            var key = DERP.Locations.Location.NormalizeCode(code);
            return (await services.GetRequiredService<LocationsDbContext>().Locations.AsNoTracking().SingleOrDefaultAsync(l => l.Code == key, ct))?.Id
                ?? throw new KeyNotFoundException("Location was not found.");
        }
        public async Task<PurchasingAccounts> Accounts(PurchasingCliOptions options, ParseResult p, CancellationToken ct)
        {
            var environment = ConfigurationScope(p.GetValue(options.Environment));
            var flags = new[] { options.Inventory, options.Accrual, options.Payables, options.Cash };
            var names = new[] { "Inventory", "ReceivedNotInvoiced", "Payables", "Cash" };
            var ids = new Guid[4];
            for (var index = 0; index < names.Length; index++)
            {
                var number = p.GetValue(flags[index]);
                if (number is null)
                {
                    var key = ConfigurationKeys.NormalizeKey("Purchasing:Accounts:" + names[index]);
                    number = await services.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries.AsNoTracking()
                        .Where(e => e.NormalizedKey == key && e.IsActive && (e.EnvironmentName == "" || e.EnvironmentName == environment))
                        .OrderByDescending(e => e.EnvironmentName == environment).Select(e => e.Value).FirstOrDefaultAsync(ct);
                }
                if (string.IsNullOrWhiteSpace(number))
                    throw new ArgumentException($"Set Purchasing:Accounts:{names[index]} with config set, or supply {flags[index].Name}.");
                ids[index] = (await AccountAsync(services.GetRequiredService<GlDbContext>(), number, ct)).Id;
            }
            // Even reconciliations must not silently compare against an invalid/reused account mapping.
            var rows = await services.GetRequiredService<GlDbContext>().Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct);
            if (rows.Count != 4 || rows.Any(a => !a.IsActive || a.Type != (a.Id == ids[0] || a.Id == ids[3] ? AccountType.Asset : AccountType.Liability)))
                throw new ArgumentException("Purchasing requires four distinct active accounts: Inventory/Cash assets and ReceivedNotInvoiced/Payables liabilities.");
            return new(ids[0], ids[1], ids[2], ids[3]);
        }
    }

    private static Option<Guid> CallerId(string name = "--id") => new(name) { Required = true, Description = "Nonempty caller UUID; retain and reuse with the same request/actor after an ambiguous result." };
    private static Guid Nonempty(Guid id) => id != Guid.Empty ? id : throw new ArgumentException("A nonempty UUID is required.");
    private static CommandResult PreviewResult(OperationPreview preview) => new(preview,
        preview.Evaluation.Outcome is "blocked" or "denied" or "rejected" ? 2 : 0);
    private static int Page(ParseResult p, Option<int> limit, Option<int> offset)
    {
        if (p.GetValue(limit) is < 1 or > 1000 || p.GetValue(offset) < 0)
            throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        return p.GetValue(limit);
    }
    private async Task<T[]> PurchasingInput<T>(string path, CancellationToken ct)
    {
        var content = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
        var rows = JsonSerializer.Deserialize<T[]>(content, CliOutput.JsonOptions);
        if (rows is null || rows.Length == 0 || rows.Any(r => r is null))
            throw new ArgumentException("Supply a nonempty JSON array with no null entries.");
        return rows;
    }
    private sealed record ReceivingInput
    {
        public required Guid OrderLineId { get; init; }
        public required string Location { get; init; }
        public required decimal Quantity { get; init; }
    }
    private sealed record MatchingInput
    {
        public required Guid ReceiptLineId { get; init; }
        public required decimal Quantity { get; init; }
    }
    private async Task<ReceivingSelection[]> ReceivingLines(PurchasingCliContext s, string path, CancellationToken ct)
    {
        var rows = await PurchasingInput<ReceivingInput>(path, ct);
        var selected = new List<ReceivingSelection>();
        foreach (var row in rows)
            selected.Add(new(Nonempty(row.OrderLineId), await s.Location(row.Location, ct), row.Quantity));
        return selected.ToArray();
    }
    private async Task<IReadOnlyDictionary<Guid, decimal>?> MatchingLines(string? path, CancellationToken ct)
    {
        if (path is null) return null; // No file means remaining unreserved receipts, not an explicit empty selection.
        var rows = await PurchasingInput<MatchingInput>(path, ct);
        return rows.ToDictionary(r => Nonempty(r.ReceiptLineId), r => r.Quantity);
    }
}
