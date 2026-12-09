using System.Data.Common;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Migrations;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace DERP.DataLoader.Tests;

[NonParallelizable]
public sealed partial class LoadTests
{
    private string connection = null!;
    private DbContext[] contexts = [];
    private NpgsqlDataSource source = null!;
    private DataFixture fixture = null!;
    private CustomersDbContext Customers => contexts.OfType<CustomersDbContext>().Single();
    private VendorsDbContext Vendors => contexts.OfType<VendorsDbContext>().Single();
    private InventoryDbContext Items => contexts.OfType<InventoryDbContext>().Single();
    private WarehouseDbContext Warehouses => contexts.OfType<WarehouseDbContext>().Single();
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();
    private ConfigurationDbContext Configuration => contexts.OfType<ConfigurationDbContext>().Single();
    private PurchasingDbContext Purchasing => contexts.OfType<PurchasingDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        fixture = new();
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_loader_test_" + Guid.NewGuid().ToString("N") };
        connection = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connection);
        foreach (var db in contexts) await db.Database.MigrateAsync();
        source = NpgsqlDataSource.Create(connection);
        await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
        // Company setup references shared configuration; it does not define terms.
        await new DERP.PaymentTerms.PaymentTermOperations(source, TimeProvider.System, new Actor(), new Allow())
            .Create(new(Guid.Parse("83b22b88-e850-4f29-b835-dc7d8404cd30"), "NET30", "Net 30", DERP.PaymentTerms.PaymentTermKind.NetDays, 30));
    }
    [TearDown]
    public async Task TearDown()
    {
        if (source is not null) await source.DisposeAsync();
        foreach (var db in contexts) await db.DisposeAsync();
        if (connection is not null)
        {
            await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connection));
            await db.Database.EnsureDeletedAsync();
        }
        fixture?.Dispose();
    }

    private DataLoader Loader(IOperationAuthorizer? authorizer = null) => new(source, TimeProvider.System, new Actor(), authorizer ?? new Allow());
    private sealed record Actor(string ActorId = "data-loader-test") : ICurrentActor;
    private sealed class Allow : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
    private sealed class Deny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    [Test]
    public async Task Loads_v23_atomically_and_unchanged_rerun_preserves_all_identities_and_versions()
    {
        var result = await Loader().LoadAsync(fixture.Directory);
        Assert.That(result.Committed, Is.True);
        Assert.That(result.PostingReady, Is.True);
        Assert.That(await Customers.Customers.CountAsync(), Is.EqualTo(3));
        Assert.That(await Vendors.Vendors.CountAsync(), Is.EqualTo(2));
        Assert.That(await Items.Items.CountAsync(), Is.EqualTo(12));
        Assert.That(await Warehouses.Warehouses.CountAsync(), Is.EqualTo(1));
        Assert.That(await Gl.Accounts.CountAsync(), Is.EqualTo(13));
        foreach (var (prefix, role, number, type) in new[] { ("Sales", "ShippingRevenue", "4000-10", AccountType.Revenue), ("Sales", "TaxPayable", "2000-10", AccountType.Liability), ("Purchasing", "FreightExpense", "6100", AccountType.Expense), ("Purchasing", "PurchaseTaxExpense", "6200", AccountType.Expense) })
        {
            var mapping = result.PostingAccounts.Single(p => p.Key == prefix + ":Accounts:" + role);
            var account = await Gl.Accounts.AsNoTracking().SingleAsync(a => a.Number == number);
            Assert.That(mapping.AccountId, Is.EqualTo(account.Id));
            Assert.That(account.Type, Is.EqualTo(type));
            Assert.That(account.IsActive, Is.True);
            Assert.That(await Configuration.ConfigurationEntries.Where(c => c.Key == mapping.Key).Select(c => c.Value).SingleAsync(), Is.EqualTo(number));
        }
        Assert.That(await Purchasing.SupplierItems.CountAsync(), Is.EqualTo(12));
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.EqualTo(11));
        var ar = contexts.OfType<DERP.Receivables.ReceivablesDbContext>().Single();
        var ap = contexts.OfType<DERP.Payables.PayablesDbContext>().Single();
        Assert.That(await ar.FinancialSettings.CountAsync(), Is.EqualTo(3));
        Assert.That(await ap.FinancialSettings.CountAsync(), Is.EqualTo(2));
        var rebecca = await Customers.Customers.SingleAsync(c => c.Number == "0002");
        var net30 = await contexts.OfType<DERP.PaymentTerms.PaymentTermsDbContext>().Single().Terms.SingleAsync(t => t.Code == "NET30");
        Assert.That(await ar.FinancialSettings.AnyAsync(p => p.Id == rebecca.Id && p.DefaultTermId == net30.Id && p.CreditLimit == 500), Is.True);
        Assert.That(await ar.FinancialSettings.Where(p => p.Id != rebecca.Id).AllAsync(p => p.DefaultTermId == DERP.PaymentTerms.PaymentTerm.PrepayId && p.CreditLimit == 0), Is.True);
        Assert.That(await ap.FinancialSettings.AllAsync(p => p.DefaultTermId == DERP.PaymentTerms.PaymentTerm.PrepayId && p.CreditLimit == 0), Is.True);
        Assert.That(await contexts.OfType<DERP.PaymentTerms.PaymentTermsDbContext>().Single().Terms.CountAsync(), Is.EqualTo(2));
        var before = await Items.Items.AsNoTracking().OrderBy(i => i.Number).Select(i => new { i.Id, i.Version, i.CreatedBy, i.ModifiedAt }).ToArrayAsync();
        Assert.That(before.All(i => i.CreatedBy == "data-loader-test"), Is.True);
        var configVersions = await Configuration.ConfigurationEntries.AsNoTracking().OrderBy(c => c.Key).Select(c => c.Version).ToArrayAsync();
        var supplierVersions = await Purchasing.SupplierItems.AsNoTracking().OrderBy(c => c.Id).Select(c => c.Version).ToArrayAsync();
        var repeated = await Loader().LoadAsync(fixture.Directory);
        Assert.That(await Configuration.ConfigurationEntries.AsNoTracking().OrderBy(c => c.Key).Select(c => c.Version).ToArrayAsync(), Is.EqualTo(configVersions));
        Assert.That(await Purchasing.SupplierItems.AsNoTracking().OrderBy(c => c.Id).Select(c => c.Version).ToArrayAsync(), Is.EqualTo(supplierVersions));
        Assert.That(repeated.Changes.All(c => c.Kind == ChangeKind.Unchanged), Is.True);
        Assert.That(await Items.Items.AsNoTracking().OrderBy(i => i.Number).Select(i => new { i.Id, i.Version, i.CreatedBy, i.ModifiedAt }).ToArrayAsync(), Is.EqualTo(before));
        Assert.That(await Configuration.ConfigurationEntries.AsNoTracking().Where(c => c.Key == "Sales:Accounts:Cash").Select(c => c.Value).SingleAsync(), Is.EqualTo("1000"));
        var inventoryIds = await Items.Items.Select(i => i.Id).ToArrayAsync();
        Assert.That(await Purchasing.SupplierItems.AllAsync(l => inventoryIds.Contains(l.ItemId)), Is.True);
    }

    [Test]
    public async Task Company_loading_requires_existing_shared_terms_and_never_creates_them()
    {
        fixture.Change("customers.json", n => n["items"]![1]!["paymentTermCode"] = "NET99");
        Assert.ThrowsAsync<DataLoadException>(() => Loader().LoadAsync(fixture.Directory));
        Assert.That(await Customers.Customers.CountAsync(), Is.Zero);
        Assert.That(await contexts.OfType<DERP.PaymentTerms.PaymentTermsDbContext>().Single().Terms.AnyAsync(t => t.Code == "NET99"), Is.False);
    }

    [Test]
    public async Task Preview_is_read_only_and_execution_replans_after_new_rows_arrive()
    {
        var preview = await Loader().PreviewAsync(fixture.Directory);
        Assert.That(preview.Committed, Is.False);
        Assert.That(preview.Changes.All(c => c.Kind == ChangeKind.Inserted), Is.True);
        Assert.That(await Items.Items.CountAsync(), Is.Zero);
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.Zero);
        Customers.Add(new Customer("0001", "Manual name"));
        await Customers.SaveChangesAsync();
        var result = await Loader().LoadAsync(fixture.Directory);
        Assert.That(result.Changes.Single(c => c.Key == "0001").Kind, Is.EqualTo(ChangeKind.Updated));
        Assert.That(await Customers.Customers.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task Insert_only_skips_existing_and_update_only_skips_missing_in_every_type()
    {
        var empty = await Loader().LoadAsync(fixture.Directory, new(LoadMode.UpdateOnly));
        Assert.That(empty.Committed, Is.True);
        Assert.That(empty.PostingReady, Is.False);
        Assert.That(empty.Changes.All(c => c.Kind == ChangeKind.Skipped && c.Reason == "not-found"), Is.True);
        Assert.That(await Items.Items.CountAsync(), Is.Zero);
        await Loader().LoadAsync(fixture.Directory);
        fixture.Change("items.json", n => { n["items"]![0]!["name"] = "Changed"; n["items"]![0]!["stockingUnit"] = "BOX"; });
        var skipped = await Loader().LoadAsync(fixture.Directory, new(LoadMode.InsertOnly));
        Assert.That(skipped.Changes.All(c => c.Kind == ChangeKind.Skipped), Is.True);
        Assert.That(await Items.Items.AnyAsync(i => i.Name == "Changed"), Is.False);
        Assert.ThrowsAsync<DataLoadException>(async () => await Loader().LoadAsync(fixture.Directory, new(LoadMode.UpdateOnly)));
    }

    [Test]
    public async Task Updates_merge_optional_fields_preserve_profiles_and_retain_UUIDs()
    {
        await Loader().LoadAsync(fixture.Directory);
        var before = await Customers.Customers.AsNoTracking().SingleAsync(c => c.Number == "0001");
        var item = await Items.Items.Include(i => i.MeasurementProfiles).OrderBy(i => i.Number).FirstAsync();
        var profile = item.AddPackagedMeasurements(1, 1, 1, 1, LengthUnit.Inch, 1, MassUnit.Pound);
        await Items.SaveChangesAsync();
        fixture.Change("items.json", n => n["items"]![0]!["standardPrice"] = 99);
        fixture.Change("customers.json", n =>
        {
            n["items"]![0]!["name"] = "Updated name";
            n["items"]![0]!.AsObject().Remove("email");
            n["items"]![0]!["phone"] = null;
            n["items"]![0]!["isActive"] = false;
        });
        var result = await Loader().LoadAsync(fixture.Directory, new(LoadMode.UpdateOnly));
        var after = await Customers.Customers.AsNoTracking().SingleAsync(c => c.Number == before.Number);
        Assert.That(result.Changes.Single(c => c.Key == before.Number).Kind, Is.EqualTo(ChangeKind.Updated));
        Assert.That(after.Id, Is.EqualTo(before.Id));
        Assert.That(after.Email, Is.EqualTo(before.Email));
        Assert.That(after.Phone, Is.Null);
        Assert.That(after.IsActive, Is.False);
        Assert.That(after.ModifiedBy, Is.EqualTo("data-loader-test"));
        Items.ChangeTracker.Clear();
        var retained = await Items.Items.Include(i => i.MeasurementProfiles).SingleAsync(i => i.Id == item.Id);
        Assert.That(retained.MeasurementProfiles.Single().Id, Is.EqualTo(profile.Id));
    }

    [Test]
    public async Task Supplier_commercial_updates_participate_in_unchanged_detection_and_preserve_omitted_preference()
    {
        await Loader().LoadAsync(fixture.Directory);
        fixture.Change("supplier-items.json", n =>
        {
            n["items"]![0]!["unitPrice"] = 0;
            n["items"]![0]!["vendorItemNumber"] = "ACTUAL-VENDOR-SKU";
            n["items"]![0]!["isPreferred"] = true;
        });
        await Loader().LoadAsync(fixture.Directory);
        var row = await Purchasing.SupplierItems.AsNoTracking().SingleAsync(s => s.VendorItemNumber == "ACTUAL-VENDOR-SKU");
        Assert.That(row.UnitPrice, Is.Zero);
        Assert.That(row.IsPreferred, Is.True);
        fixture.Change("supplier-items.json", n => n["items"]![0]!.AsObject().Remove("isPreferred"));
        var result = await Loader().LoadAsync(fixture.Directory);
        Assert.That(result.Changes.Where(c => c.Type == "supplierItems").All(c => c.Kind == ChangeKind.Unchanged), Is.True);
        Assert.That((await Purchasing.SupplierItems.AsNoTracking().SingleAsync(s => s.Id == row.Id)).Version, Is.EqualTo(row.Version));
    }

    [Test]
    public async Task Late_authorization_failure_rolls_back_prior_master_and_configuration_saves()
    {
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Loader(new Deny()).LoadAsync(fixture.Directory));
        Assert.That(await Customers.Customers.CountAsync(), Is.Zero);
        Assert.That(await Items.Items.CountAsync(), Is.Zero);
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.That(await Purchasing.SupplierItems.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Late_failure_rolls_back_updates_to_preexisting_records_too()
    {
        await Loader().LoadAsync(fixture.Directory);
        var before = await Customers.Customers.AsNoTracking().SingleAsync(c => c.Number == "0001");
        fixture.Change("customers.json", n => n["items"]![0]!["name"] = "Must roll back");
        fixture.Change("supplier-items.json", n => n["items"]![0]!["leadTimeDays"] = 100);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Loader(new Deny()).LoadAsync(fixture.Directory));
        var after = await Customers.Customers.AsNoTracking().SingleAsync(c => c.Number == before.Number);
        Assert.That(after.Name, Is.EqualTo(before.Name));
        Assert.That(after.Version, Is.EqualTo(before.Version));
    }

    [Test]
    public async Task Inactive_vendor_or_immutable_account_mismatch_fails_before_saving()
    {
        fixture.Change("vendors.json", n => n["items"]![0]!["isActive"] = false);
        Assert.ThrowsAsync<DataLoadException>(async () => await Loader().LoadAsync(fixture.Directory));
        Assert.That(await Items.Items.CountAsync(), Is.Zero);
        fixture.Change("vendors.json", n => n["items"]![0]!["isActive"] = true);
        await Loader().LoadAsync(fixture.Directory);
        // Equity account is not a posting role, so this reaches database immutable validation.
        fixture.Change("accounts.json", n => n["items"]![5]!["type"] = "Expense");
        Assert.ThrowsAsync<DataLoadException>(async () => await Loader().LoadAsync(fixture.Directory));
    }

    [Test]
    public async Task Omitted_purchase_charge_roles_preserve_previously_saved_configuration()
    {
        await Loader().LoadAsync(fixture.Directory);
        var before = await Configuration.ConfigurationEntries.AsNoTracking()
            .Where(c => c.Key == "Purchasing:Accounts:FreightExpense" || c.Key == "Purchasing:Accounts:PurchaseTaxExpense")
            .OrderBy(c => c.Key).Select(c => new { c.Key, c.Value, c.Version }).ToArrayAsync();
        fixture.Change("posting-accounts.json", n =>
        {
            n["procureToPay"]!.AsObject().Remove("freightExpense");
            n["procureToPay"]!.AsObject().Remove("purchaseTaxExpense");
        });
        var result = await Loader().LoadAsync(fixture.Directory);
        var after = await Configuration.ConfigurationEntries.AsNoTracking()
            .Where(c => c.Key == "Purchasing:Accounts:FreightExpense" || c.Key == "Purchasing:Accounts:PurchaseTaxExpense")
            .OrderBy(c => c.Key).Select(c => new { c.Key, c.Value, c.Version }).ToArrayAsync();
        Assert.That(after, Is.EqualTo(before));
        Assert.That(result.PostingAccounts.Length, Is.EqualTo(9));
        Assert.That(result.Changes.Any(c => c.Key == "Purchasing:Accounts:FreightExpense"
            || c.Key == "Purchasing:Accounts:PurchaseTaxExpense"), Is.False);
    }

    [Test]
    public async Task Configuration_scopes_soft_deletion_and_skipped_retained_roles_are_validated()
    {
        await Loader().LoadAsync(fixture.Directory);
        var entry = await Configuration.ConfigurationEntries.SingleAsync(c => c.Key == "Sales:Accounts:Cash");
        Configuration.Remove(entry); await Configuration.SaveChangesAsync();
        await Loader().LoadAsync(fixture.Directory);
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.EqualTo(11));
        var scoped = await Loader().LoadAsync(fixture.Directory, new(Environment: "Development"));
        Assert.That(scoped.PostingAccounts.All(p => p.SourceEnvironment == "Development"), Is.True);
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.EqualTo(22));
        // Insert-only must validate retained configuration, not pretend JSON will overwrite it.
        await new DerpConfigurationStore(Configuration).SetAsync(new("Sales:Accounts:Cash", "1100"));
        Assert.ThrowsAsync<DataLoadException>(async () => await Loader().LoadAsync(fixture.Directory, new(LoadMode.InsertOnly)));
    }

    [Test]
    public async Task Update_only_mixed_targets_skips_missing_and_never_creates_them()
    {
        Customers.Add(new Customer("0001", "Old"));
        Vendors.Add(new Vendor("VEND-THREAD", "Old vendor"));
        Items.Add(new Item("UNRELATED", "Keep unrelated"));
        await Customers.SaveChangesAsync(); await Vendors.SaveChangesAsync(); await Items.SaveChangesAsync();
        var result = await Loader().LoadAsync(fixture.Directory, new(LoadMode.UpdateOnly));
        Assert.That(result.Changes.Count(c => c.Kind == ChangeKind.Updated), Is.EqualTo(2));
        Assert.That(result.PostingReady, Is.False);
        Assert.That(await Customers.Customers.CountAsync(), Is.EqualTo(1));
        Assert.That(await Vendors.Vendors.CountAsync(), Is.EqualTo(1));
        Assert.That(await Items.Items.CountAsync(), Is.EqualTo(1));
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.Zero);
        Assert.That(await Purchasing.SupplierItems.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Existing_configuration_cannot_reference_a_skipped_missing_account()
    {
        await new DerpConfigurationStore(Configuration).SetAsync(new("Sales:Accounts:Cash", "1000"));
        Assert.ThrowsAsync<DataLoadException>(async () => await Loader().LoadAsync(fixture.Directory, new(LoadMode.UpdateOnly)));
        Assert.That(await Items.Items.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Cancellation_during_late_domain_revalidation_rolls_back_prior_saves()
    {
        using var cancellation = new CancellationTokenSource();
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await Loader(new CancelOnAuthorization(cancellation)).LoadAsync(fixture.Directory, ct: cancellation.Token));
        Assert.That(await Customers.Customers.CountAsync(), Is.Zero);
        Assert.That(await Configuration.ConfigurationEntries.CountAsync(), Is.Zero);
    }
    private sealed class CancelOnAuthorization(CancellationTokenSource source) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        { source.Cancel(); return Task.FromResult(true); }
    }

    [Test]
    public async Task A_serialization_failure_rebuilds_the_entire_snapshot_before_retry()
    {
        var fail = new FailOnce();
        var loader = new DataLoader(source, TimeProvider.System, new Actor(), new Allow()) { Interceptors = [fail] };
        var result = await loader.LoadAsync(fixture.Directory);
        Assert.That(result.Committed, Is.True);
        Assert.That(fail.Attempts, Is.GreaterThan(1));
        Assert.That(await Items.Items.CountAsync(), Is.EqualTo(12));
    }
    private sealed class FailOnce : DbCommandInterceptor
    {
        public int Attempts;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (++Attempts == 1) throw new PostgresException("Injected serialization conflict", "ERROR", "ERROR", "40001");
            return ValueTask.FromResult(result);
        }
    }

    [Test]
    public async Task Concurrent_loaders_converge_without_duplicates()
    {
        await Task.WhenAll(Loader().LoadAsync(fixture.Directory), Loader().LoadAsync(fixture.Directory));
        Assert.That(await Items.Items.CountAsync(), Is.EqualTo(12));
        Assert.That(await Purchasing.SupplierItems.CountAsync(), Is.EqualTo(12));
    }

    [Test]
    public async Task Resolver_queries_do_not_grow_with_input_row_count()
    {
        var count = new SelectCounter();
        var loader = new DataLoader(source, TimeProvider.System, new Actor(), new Allow()) { Interceptors = [count] };
        await loader.PreviewAsync(fixture.Directory);
        var small = count.Count;
        fixture.Change("customers.json", n =>
        {
            for (var i = 0; i < 100; i++)
                n["items"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["number"] = "EXTRA-" + i, ["name"] = "Extra " + i, ["isActive"] = true });
        });
        count.Count = 0;
        await loader.PreviewAsync(fixture.Directory);
        Assert.That(count.Count, Is.EqualTo(small));
        Assert.That(small, Is.EqualTo(11), "Ledger prerequisite, configuration, masters, accounts, supplier links, shared terms and two financial-settings batches are each resolved once.");
    }
    private sealed class SelectCounter : DbCommandInterceptor
    {
        public int Count;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("SELECT", StringComparison.Ordinal)) Count++;
            return ValueTask.FromResult(result);
        }
    }

    [Test]
    public void Pure_resolver_indexes_once_and_uses_explicit_public_keys_not_UUIDs()
    {
        var enumerations = 0;
        IEnumerable<Customer> Rows() { enumerations++; yield return new Customer("KEY", "Customer"); }
        var resolver = new RecordResolver<Customer>(Rows(), c => c.Number);
        var first = resolver.Find("KEY");
        Assert.That(first, Is.Not.Null);
        Assert.That(resolver.Find("KEY"), Is.SameAs(first));
        Assert.That(resolver.Find("key"), Is.Null);
        resolver.Add("NEW", new Customer("NEW", "New"));
        Assert.That(resolver.Find("NEW"), Is.Not.Null);
        Assert.That(enumerations, Is.EqualTo(1));
    }
}
