using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.OrderToCash;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private sealed class SalesCliOptions
    {
        public Option<string?> Environment { get; } = new("--environment") { Recursive = true, Description = "Database account-mapping environment; omitted means global." };
        public Option<string?> Receivables { get; } = new("--ar-account") { Recursive = true };
        public Option<string?> Revenue { get; } = new("--revenue-account") { Recursive = true };
        public Option<string?> Cash { get; } = new("--cash-account") { Recursive = true };
        public void AddTo(Command group)
        {
            foreach (var option in new Option[] { Environment, Receivables, Revenue, Cash }) group.Options.Add(option);
        }
    }

    private void BindSales(Command command, SalesCliOptions options, bool writes,
        Func<SalesCliContext, ParseResult, CancellationToken, Task<CommandResult>> action, bool accounts = false)
    {
        BindHost(command, writes, async (connectionString, actorId, parse, ct) =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICurrentActor>(new CliActor(actorId));
            void Configure(DerpDataOptions o) { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; }
            services.AddDerpConfiguration(Configure);
            services.AddDerpGl(Configure);
            services.AddDerpInventory(Configure);
            services.AddDerpWarehouse(Configure);
            services.AddDerpCustomers(Configure);
            services.AddDerpSales(Configure);
            services.AddDerpReceivables(Configure);
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            await using var source = NpgsqlDataSource.Create(connectionString);
            var context = new SalesCliContext(scope.ServiceProvider);
            var mappings = accounts ? await context.Accounts(options, parse, ct) : new AccountingAccounts(Guid.Empty, Guid.Empty, Guid.Empty);
            var taxRates = await context.Setting("Tax:Stub:Rates", options, parse, ct);
            var taxable = await context.Setting("Tax:Stub:ShippingTaxable", options, parse, ct);
            var carriers = FreightCatalog.Parse(await context.Setting(FreightCatalog.Key, options, parse, ct));
            var shipVia = ShipViaCatalog.Parse(await context.Setting(ShipViaCatalog.Key, options, parse, ct));
            var exemptions = await context.Setting(DERP.Tax.StubTaxOptions.ExemptionsKey, options, parse, ct);
            context.Addresses = new CustomerAddressOperations(source, TimeProvider.System, new CliActor(actorId), new TrustedLocalWorkflowAuthorizer());
            context.Workflow = new SalesAccounting(source, mappings, TimeProvider.System,
                new CliActor(actorId), new TrustedLocalWorkflowAuthorizer(), DERP.Tax.StubTaxProvider.FromJson(taxRates, taxable is null || bool.Parse(taxable), exemptions), new SimulatedFreightProvider(), () => carriers, () => shipVia, DERP.ApplicationComposition.EventPublisherComposition.Create(new CliActor(actorId)));
            return await action(context, parse, ct);
        });
    }

    private sealed class SalesCliContext(IServiceProvider services)
    {
        public CustomerAddressOperations Addresses { get; set; } = null!;
        public CustomersDbContext Customers => services.GetRequiredService<CustomersDbContext>();
        public SalesAccounting Workflow { get; set; } = null!;
        public SalesDbContext So => services.GetRequiredService<SalesDbContext>();
        public ReceivablesDbContext Ar => services.GetRequiredService<ReceivablesDbContext>();
        public async Task<SalesOrder> Order(Guid id, CancellationToken ct) =>
            await So.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Sales order was not found.");
        public async Task<Invoice> Invoice(Guid id, CancellationToken ct) =>
            await Ar.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Customer invoice was not found.");
        public async Task<Receipt> Receipt(Guid id, CancellationToken ct) =>
            await Ar.Receipts.AsNoTracking().SingleOrDefaultAsync(r => r.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Cash receipt was not found.");
        public async Task<Guid> Customer(string number, CancellationToken ct)
        {
            var key = DERP.Customers.Customer.NormalizeNumber(number);
            return (await services.GetRequiredService<CustomersDbContext>().Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Number == key, ct))?.Id
                ?? throw new KeyNotFoundException("Customer was not found.");
        }
        public async Task<Guid> Item(string number, CancellationToken ct)
        {
            var key = DERP.Inventory.Item.NormalizeNumber(number);
            return (await services.GetRequiredService<InventoryDbContext>().Items.AsNoTracking().SingleOrDefaultAsync(i => i.Number == key, ct))?.Id
                ?? throw new KeyNotFoundException("Item was not found.");
        }
        public async Task<Guid> Bin(string warehouse, string? bin, CancellationToken ct) =>
            await BinAsync(services.GetRequiredService<WarehouseDbContext>(), await WarehouseFacility(warehouse, ct), bin, ct);
        public async Task<Guid> WarehouseFacility(string code, CancellationToken ct)
        {
            var key = DERP.Warehouse.WarehouseFacility.NormalizeCode(code);
            return (await services.GetRequiredService<WarehouseDbContext>().Warehouses.AsNoTracking().SingleOrDefaultAsync(l => l.Code == key, ct))?.Id
                ?? throw new KeyNotFoundException("Warehouse was not found.");
        }
        public async Task<string?> Setting(string name, SalesCliOptions options, ParseResult p, CancellationToken ct)
        {
            var environment = ConfigurationScope(p.GetValue(options.Environment));
            var key = ConfigurationKeys.NormalizeKey(name);
            return await services.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries.AsNoTracking()
                .Where(e => e.NormalizedKey == key && e.IsActive && (e.EnvironmentName == "" || e.EnvironmentName == environment))
                .OrderByDescending(e => e.EnvironmentName == environment).Select(e => e.Value).FirstOrDefaultAsync(ct);
        }
        public async Task<AccountingAccounts> Accounts(SalesCliOptions options, ParseResult p, CancellationToken ct)
        {
            var environment = ConfigurationScope(p.GetValue(options.Environment));
            var flags = new[] { options.Receivables, options.Revenue, options.Cash };
            var names = new[] { "Receivables", "Revenue", "Cash" };
            var ids = new Guid[3];
            for (var index = 0; index < names.Length; index++)
            {
                var number = p.GetValue(flags[index]);
                if (number is null)
                {
                    var key = ConfigurationKeys.NormalizeKey("Sales:Accounts:" + names[index]);
                    number = await services.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries.AsNoTracking()
                        .Where(e => e.NormalizedKey == key && e.IsActive && (e.EnvironmentName == "" || e.EnvironmentName == environment))
                        .OrderByDescending(e => e.EnvironmentName == environment).Select(e => e.Value).FirstOrDefaultAsync(ct);
                }
                if (string.IsNullOrWhiteSpace(number))
                    throw new ArgumentException($"Set Sales:Accounts:{names[index]} with config set, or supply {flags[index].Name}.");
                ids[index] = (await AccountAsync(services.GetRequiredService<GlDbContext>(), number, ct)).Id;
            }
            var rows = await services.GetRequiredService<GlDbContext>().Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct);
            if (rows.Count != 3 || rows.Any(a => !a.IsActive || a.Type != (a.Id == ids[1] ? AccountType.Revenue : AccountType.Asset)))
                throw new ArgumentException("Sales requires three distinct active accounts: Receivables/Cash assets and Revenue revenue.");
            async Task<Guid> Optional(string name)
            {
                var number = await Setting("Sales:Accounts:" + name, options, p, ct);
                return string.IsNullOrWhiteSpace(number) ? Guid.Empty : (await AccountAsync(services.GetRequiredService<GlDbContext>(), number, ct)).Id;
            }
            return new(ids[0], ids[1], ids[2], await Optional("TaxPayable"), await Optional("ShippingRevenue"));
        }
    }

    private sealed record ShippingInput
    {
        public required Guid OrderLineId { get; init; }
        public required string Warehouse { get; init; }
        private string? bin;
        public string? Bin
        {
            get => bin;
            init { ArgumentException.ThrowIfNullOrWhiteSpace(value); bin = value; }
        }
        public required decimal Quantity { get; init; }
    }
    private sealed record BillingInput
    {
        public required Guid OrderLineId { get; init; }
        public required decimal Quantity { get; init; }
    }
    private async Task<ShippingSelection[]> ShipmentLines(SalesCliContext s, string path, CancellationToken ct)
    {
        var rows = await SelectionInput<ShippingInput>(path, ct);
        var selected = new List<ShippingSelection>();
        foreach (var row in rows)
            selected.Add(new(Nonempty(row.OrderLineId), await s.Bin(row.Warehouse, row.Bin, ct), row.Quantity));
        return selected.ToArray();
    }
    private async Task<IReadOnlyDictionary<Guid, decimal>?> BillingLines(string? path, CancellationToken ct)
    {
        if (path is null) return null;
        var rows = await SelectionInput<BillingInput>(path, ct);
        return rows.ToDictionary(r => Nonempty(r.OrderLineId), r => r.Quantity);
    }
}
