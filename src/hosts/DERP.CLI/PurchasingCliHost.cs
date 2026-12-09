using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions;
using DERP.ProcureToPay;
using DERP.Configuration;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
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
        Func<PurchasingCliContext, ParseResult, CancellationToken, Task<CommandResult>> action, bool accounts = false,
        Func<ParseResult, Guid>? invoicePosting = null, bool paymentPosting = false)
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
            services.AddDerpVendors(Configure);
            services.AddDerpPurchasing(Configure);
            services.AddDerpPayables(Configure);
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            await using var source = NpgsqlDataSource.Create(connectionString);
            var context = new PurchasingCliContext(scope.ServiceProvider);
            var mappings = !accounts ? new PurchasingAccounts(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty)
                : paymentPosting ? await context.PayablesAccounts(options, parse, true, ct)
                : invoicePosting is not null && (await context.Invoice(invoicePosting(parse), ct)).Kind == InvoiceKind.ExpenseBill
                    ? await context.PayablesAccounts(options, parse, false, ct) : await context.Accounts(options, parse, ct);
            context.Inventory = new DERP.Planning.InventoryPlanningInquiry(source, TimeProvider.System, new TrustedLocalWorkflowAuthorizer());
            context.Planning = new DERP.Planning.PlanningOperations(source, TimeProvider.System, new TrustedLocalWorkflowAuthorizer());
            context.Proposals = new DERP.Planning.PurchaseProposalOperations(source, TimeProvider.System, new CliActor(actorId), new TrustedLocalWorkflowAuthorizer());
            context.Workflow = new PurchasingAccounting(source, mappings, TimeProvider.System,
                new CliActor(actorId), new TrustedLocalWorkflowAuthorizer(), DERP.ApplicationComposition.EventPublisherComposition.Create(new CliActor(actorId)));
            return await action(context, parse, ct);
        });
    }

    private sealed class PurchasingCliContext(IServiceProvider services)
    {
        public PurchasingAccounting Workflow { get; set; } = null!;
        public DERP.Planning.InventoryPlanningInquiry Inventory { get; set; } = null!;
        public DERP.Planning.PlanningOperations Planning { get; set; } = null!;
        public DERP.Planning.PurchaseProposalOperations Proposals { get; set; } = null!;
        public PurchasingDbContext Po => services.GetRequiredService<PurchasingDbContext>();
        public GlDbContext Gl => services.GetRequiredService<GlDbContext>();
        public PayablesDbContext Ap => services.GetRequiredService<PayablesDbContext>();
        public async Task<PurchaseOrder> Order(Guid id, CancellationToken ct) =>
            await Po.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == Nonempty(id), ct)
                ?? throw new KeyNotFoundException("Purchase order was not found.");
        public async Task<Invoice> Invoice(Guid id, CancellationToken ct) =>
            await Ap.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.ExpenseLines).SingleOrDefaultAsync(i => i.Id == Nonempty(id), ct)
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
        public async Task<Guid> Bin(string warehouse, string? bin, CancellationToken ct) =>
            await BinAsync(services.GetRequiredService<WarehouseDbContext>(), await WarehouseFacility(warehouse, ct), bin, ct);
        public async Task<Guid> WarehouseFacility(string code, CancellationToken ct)
        {
            var key = DERP.Warehouse.WarehouseFacility.NormalizeCode(code);
            return (await services.GetRequiredService<WarehouseDbContext>().Warehouses.AsNoTracking().SingleOrDefaultAsync(l => l.Code == key, ct))?.Id
                ?? throw new KeyNotFoundException("Warehouse was not found.");
        }
        public async Task<PurchasingAccounts> PayablesAccounts(PurchasingCliOptions options, ParseResult p, bool cash, CancellationToken ct)
        {
            var environment = ConfigurationScope(p.GetValue(options.Environment));
            async Task<Guid> Resolve(string role, Option<string?> flag, AccountType type)
            {
                var key = ConfigurationKeys.NormalizeKey("Purchasing:Accounts:" + role);
                var number = p.GetValue(flag) ?? await services.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries.AsNoTracking()
                    .Where(e => e.NormalizedKey == key && e.IsActive && (e.EnvironmentName == "" || e.EnvironmentName == environment))
                    .OrderByDescending(e => e.EnvironmentName == environment).Select(e => e.Value).FirstOrDefaultAsync(ct);
                if (string.IsNullOrWhiteSpace(number)) throw new ArgumentException($"Configure Purchasing:Accounts:{role} or supply {flag.Name}.");
                var account = await AccountAsync(Gl, number, ct);
                if (!account.IsActive || account.Type != type) throw new ArgumentException($"The {role} account must be active and of type {type}.");
                return account.Id;
            }
            return new(Guid.Empty, Guid.Empty, await Resolve("Payables", options.Payables, AccountType.Liability),
                cash ? await Resolve("Cash", options.Cash, AccountType.Asset) : Guid.Empty);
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
            async Task<Guid> ChargeAccount(string name)
            {
                var key = ConfigurationKeys.NormalizeKey("Purchasing:Accounts:" + name);
                var number = await services.GetRequiredService<ConfigurationDbContext>().ConfigurationEntries.AsNoTracking()
                    .Where(e => e.NormalizedKey == key && e.IsActive && (e.EnvironmentName == "" || e.EnvironmentName == environment))
                    .OrderByDescending(e => e.EnvironmentName == environment).Select(e => e.Value).FirstOrDefaultAsync(ct);
                return string.IsNullOrWhiteSpace(number) ? Guid.Empty
                    : (await AccountAsync(services.GetRequiredService<GlDbContext>(), number, ct)).Id;
            }
            return new(ids[0], ids[1], ids[2], ids[3], await ChargeAccount("FreightExpense"), await ChargeAccount("PurchaseTaxExpense"));
        }
    }

    private sealed record ReceivingInput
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
    private sealed record MatchingInput
    {
        public required Guid ReceiptLineId { get; init; }
        public required decimal Quantity { get; init; }
    }
    private async Task<ReceivingSelection[]> ReceivingLines(PurchasingCliContext s, string path, CancellationToken ct)
    {
        var rows = await SelectionInput<ReceivingInput>(path, ct);
        var selected = new List<ReceivingSelection>();
        foreach (var row in rows)
            selected.Add(new(Nonempty(row.OrderLineId), await s.Bin(row.Warehouse, row.Bin, ct), row.Quantity));
        return selected.ToArray();
    }
    private async Task<IReadOnlyDictionary<Guid, decimal>?> MatchingLines(string? path, CancellationToken ct)
    {
        if (path is null) return null; // No file means remaining unreserved receipts, not an explicit empty selection.
        var rows = await SelectionInput<MatchingInput>(path, ct);
        return rows.ToDictionary(r => Nonempty(r.ReceiptLineId), r => r.Quantity);
    }
}
