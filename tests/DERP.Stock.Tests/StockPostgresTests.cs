using System.Text.Json;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Stock.Tests;

[NonParallelizable]
public sealed class StockPostgresTests
{
    private string databaseName = null!;
    private string adminConnection = null!;
    private NpgsqlDataSource source = null!;
    private InventoryDbContext inventory = null!;
    private WarehouseDbContext warehouses = null!;
    private StockDbContext stock = null!;
    private StockOperations operations = null!;
    private readonly Permission permission = new();
    private Item item = null!;
    private WarehouseFacility main = null!;
    private WarehouseFacility other = null!;
    private static readonly DateOnly Date = new(2026, 10, 20);

    private sealed class Permission : IOperationAuthorizer
    {
        public Guid? DeniedResource { get; set; }
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(resourceId != DeniedResource);
    }

    private sealed record Actor(string ActorId) : ICurrentActor;

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_STOCK_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection);
        settings.Database = "postgres";
        adminConnection = settings.ConnectionString;
        databaseName = "derp_stock_test_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
            await create.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        source = NpgsqlDataSource.Create(settings.ConnectionString);
        inventory = new(ModuleContexts.Options<InventoryDbContext>(InventoryDbContext.Schema, settings.ConnectionString));
        warehouses = new(ModuleContexts.Options<WarehouseDbContext>(WarehouseDbContext.Schema, settings.ConnectionString));
        stock = new(ModuleContexts.Options<StockDbContext>(StockDbContext.Schema, settings.ConnectionString));
        await inventory.Database.MigrateAsync();
        await warehouses.Database.MigrateAsync();
        await stock.Database.MigrateAsync();
        await using (var events = new DERP.EventManagement.EventDbContext(ModuleContexts.Options<DERP.EventManagement.EventDbContext>(DERP.EventManagement.EventDbContext.Schema, settings.ConnectionString)))
            await events.Database.MigrateAsync();
        permission.DeniedResource = null;
        operations = new(source, new Actor("stock-clerk"), TimeProvider.System, permission,
            DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("stock-clerk")));
        item = new Item("WIDGET", "Widget", stockingUnit: " kg ");
        main = new WarehouseFacility("MAIN", "Main stockroom");
        other = new WarehouseFacility("OTHER", "Other stockroom");
        inventory.Add(item);
        warehouses.AddRange(main, other);
        await inventory.SaveChangesAsync();
        await warehouses.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (stock is not null) await stock.DisposeAsync();
        if (warehouses is not null) await warehouses.DisposeAsync();
        if (inventory is not null) await inventory.DisposeAsync();
        if (source is not null) await source.DisposeAsync();
        await using var admin = new NpgsqlConnection(adminConnection);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    [Test]
    public async Task Missing_publisher_fails_closed_without_committing_a_new_movement()
    {
        var unconfigured = new StockOperations(source, new Actor("stock-clerk"), TimeProvider.System, permission);
        Assert.ThrowsAsync<InvalidOperationException>(() => unconfigured.Receive(Guid.NewGuid(), item.Id, main.DefaultBinId, 1, Date, "Missing publisher"));
        Assert.That(await stock.Movements.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task All_four_real_movement_kinds_publish_their_own_versioned_contract_with_indexed_item_and_bin_references()
    {
        await Receive(); await operations.Issue(Guid.NewGuid(), item.Id, main.DefaultBinId, 1, Date, "Issue");
        await operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, 1, Date, "Adjustment");
        await operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 1, Date, "Transfer");
        await using var connection = await source.OpenConnectionAsync();
        await using var types = new NpgsqlCommand("SELECT type FROM events.event ORDER BY type", connection);
        var actual = new List<string>(); await using (var reader = await types.ExecuteReaderAsync()) while (await reader.ReadAsync()) actual.Add(reader.GetString(0));
        Assert.That(actual, Is.EquivalentTo(new[] { StockEvents.Received, StockEvents.Issued, StockEvents.Adjusted, StockEvents.Transferred }));
        await using var references = new NpgsqlCommand("SELECT count(*) FROM events.entity_reference WHERE entity_type = 'ims.inventory.item' AND entity_id = @item", connection);
        references.Parameters.AddWithValue("item", item.Id); Assert.That((long)(await references.ExecuteScalarAsync())!, Is.EqualTo(4));
    }

    private Task<StockMovement> Receive(decimal quantity = 10) =>
        operations.Receive(Guid.NewGuid(), item.Id, main.DefaultBinId, quantity, Date, "Opening receipt");

    [Test]
    public async Task Receive_ten_issue_three_and_report_seven_with_posting_evidence()
    {
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.Zero);
        var receipt = await Receive();
        await operations.Issue(Guid.NewGuid(), item.Id, main.DefaultBinId, 3, Date, "Consumed");
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(7));
        Assert.That(await operations.OnHand(item.Id, other.DefaultBinId), Is.Zero);
        var history = await operations.History(receipt.Id);
        Assert.Multiple(() =>
        {
            Assert.That(history!.StockingUnit, Is.EqualTo("KG"));
            Assert.That(history.CreatedBy, Is.EqualTo("stock-clerk"));
            Assert.That(history.CreatedAt, Is.Not.EqualTo(default(DateTimeOffset)));
            Assert.That(history.Version, Is.Not.EqualTo(Guid.Empty));
            Assert.That(history.DefinitionVersion, Is.EqualTo(2));
            Assert.That(history.MovementDate, Is.EqualTo(Date));
        });
        using var evidence = JsonDocument.Parse(history!.Evidence);
        Assert.That(evidence.RootElement.GetProperty("Evaluation").GetProperty("Outcome").GetString(), Is.EqualTo("posted"));
        Assert.That(evidence.RootElement.GetProperty("DestinationWarehouseCode").GetString(), Is.EqualTo("MAIN"));
    }

    [Test]
    public async Task Signed_adjustments_and_fractional_quantities_use_exact_stocking_units()
    {
        await Receive(10.1234m);
        await operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, -0.1234m, Date, "Count correction");
        await operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, 0.5m, Date, "Count correction");
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(10.5m));
        Assert.ThrowsAsync<StockBlockedException>(() => operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, -11, Date, "Too much"));
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task Transfer_is_one_balanced_document_and_does_not_change_total_stock()
    {
        await Receive();
        var transfer = await operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 4.25m, Date, "Move stock");
        Assert.Multiple(() =>
        {
            Assert.That(transfer.Kind, Is.EqualTo(StockMovementKind.Transfer));
            Assert.That(transfer.SourceBinId, Is.EqualTo(main.DefaultBinId));
            Assert.That(transfer.DestinationBinId, Is.EqualTo(other.DefaultBinId));
            Assert.That(transfer.Quantity, Is.EqualTo(4.25m));
        });
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(5.75m));
        Assert.That(await operations.OnHand(item.Id, other.DefaultBinId), Is.EqualTo(4.25m));
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Retried_transfer_returns_original_document_even_after_warehouse_is_deactivated()
    {
        await Receive();
        var id = Guid.NewGuid();
        var first = await operations.Transfer(id, item.Id, main.DefaultBinId, other.DefaultBinId, 4, Date, "Move");
        other.Deactivate();
        await warehouses.SaveChangesAsync();
        var repeated = await operations.Transfer(id, item.Id, main.DefaultBinId, other.DefaultBinId, 4, Date, "Move");
        Assert.That(repeated.CreatedAt, Is.EqualTo(first.CreatedAt));
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(6));
        Assert.That(await operations.OnHand(item.Id, other.DefaultBinId), Is.EqualTo(4));
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Other_items_do_not_contribute_to_availability()
    {
        var another = new Item("SECOND", "Another widget");
        inventory.Add(another);
        await inventory.SaveChangesAsync();
        await Receive();
        Assert.That(await operations.OnHand(another.Id, main.DefaultBinId), Is.Zero);
        Assert.ThrowsAsync<StockBlockedException>(() => operations.Issue(Guid.NewGuid(), another.Id, main.DefaultBinId, 1, Date, "Wrong item"));
    }

    [Test]
    public async Task Database_constraints_reject_malformed_direct_inserts()
    {
        // INSERT is not a supported business operation, but persisted shape/FKs must still hold.
        foreach (var values in new[]
        {
            "0, NULL, @main, 0", "0, NULL, @main, -1", "0, NULL, @main, 'NaN'",
            "1, NULL, @main, 1", "3, @main, @main, 1", "3, @main, NULL, 1",
            "9, NULL, @main, 1", "0, NULL, NULL, 1"
        })
        {
            await using var connection = await source.OpenConnectionAsync();
            await using var command = new NpgsqlCommand($"""
                INSERT INTO stock.movements
                    (id, kind, item_id, source_bin_id, destination_bin_id, quantity, movement_date,
                     reason, stocking_unit, definition_version, evidence, created_at, version)
                SELECT @id, v.kind, @item, v.source::uuid, v.destination::uuid, v.quantity::numeric, '2026-10-20'::date,
                    'Direct insert', 'KG', 1, jsonb_build_object(), now(), @version
                FROM (VALUES ({values})) AS v(kind, source, destination, quantity)
                """, connection);
            command.Parameters.AddWithValue("id", Guid.NewGuid());
            command.Parameters.AddWithValue("item", item.Id);
            command.Parameters.AddWithValue("main", main.DefaultBinId);
            command.Parameters.AddWithValue("version", Guid.NewGuid());
            var failure = Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.That(failure!.SqlState, Is.EqualTo(PostgresErrorCodes.CheckViolation));
        }
        Assert.That(await stock.Movements.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Transfer_insert_failure_rolls_back_all_quantity_effects()
    {
        await Receive();
        await stock.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION stock.fail_transfer() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.kind = 3 THEN RAISE EXCEPTION 'injected failure'; END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER fail_transfer BEFORE INSERT ON stock.movements FOR EACH ROW EXECUTE FUNCTION stock.fail_transfer();
            """);
        Assert.ThrowsAsync<DbUpdateException>(() => operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 4, Date, "Move"));
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(10));
        Assert.That(await operations.OnHand(item.Id, other.DefaultBinId), Is.Zero);
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Competing_reductions_cannot_overspend(bool transfer)
    {
        await Receive();
        async Task<bool> Reduce()
        {
            try
            {
                if (transfer) await operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 7, Date, "Move");
                else await operations.Issue(Guid.NewGuid(), item.Id, main.DefaultBinId, 7, Date, "Consume");
                return true;
            }
            catch (StockBlockedException) { return false; }
        }
        var results = await Task.WhenAll(Reduce(), Reduce());
        Assert.That(results.Count(r => r), Is.EqualTo(1));
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(3));
        Assert.That(await operations.OnHand(item.Id, other.DefaultBinId), Is.EqualTo(transfer ? 7 : 0));
    }

    [Test]
    public async Task Concurrent_duplicate_commands_post_once_and_verify_all_arguments_and_actor()
    {
        var id = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => operations.Receive(id, item.Id, main.DefaultBinId, 10, Date, " Receipt ")));
        Assert.That(results.Select(r => r.Id).Distinct().Count(), Is.EqualTo(1));
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(1));
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(10));
        var request = new StockRequest(id, StockMovementKind.Receipt, item.Id, null, main.DefaultBinId, 10, Date, "Receipt");
        foreach (var changed in new[]
        {
            request with { Quantity = 11 }, request with { MovementDate = Date.AddDays(1) },
            request with { Reason = "Different" }, request with { DestinationBinId = other.DefaultBinId },
            request with { Kind = StockMovementKind.Adjustment }, request with { ItemId = Guid.NewGuid() }
        })
            Assert.ThrowsAsync<InvalidOperationException>(() => operations.Post(changed));
        var anotherActor = new StockOperations(source, new Actor("another-clerk"), TimeProvider.System, permission, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor("another-clerk")));
        Assert.ThrowsAsync<InvalidOperationException>(() => anotherActor.Post(request));
    }

    [Test]
    public async Task Preview_matches_blocking_branch_and_writes_nothing()
    {
        var request = new StockRequest(Guid.NewGuid(), StockMovementKind.Transfer, item.Id, main.DefaultBinId, other.DefaultBinId, 1, Date, "Move");
        var preview = await operations.Explain(request);
        Assert.That(preview.Evaluation.Steps.Single(s => s.Id == "availability").State, Is.EqualTo(DecisionState.Failed));
        Assert.That(await stock.Movements.CountAsync(), Is.Zero);
        var blocked = Assert.ThrowsAsync<StockBlockedException>(() => operations.Post(request));
        Assert.That(blocked!.Evaluation.Outcome, Is.EqualTo(preview.Evaluation.Outcome));
        await Receive();
        Assert.That((await operations.Explain(request)).Evaluation.Outcome, Is.EqualTo("posted"));
        await operations.Post(request);
    }

    [Test]
    public async Task Missing_masters_and_inactive_destinations_are_blocked_but_inactive_stock_can_be_drained()
    {
        Assert.ThrowsAsync<StockBlockedException>(() => operations.Receive(Guid.NewGuid(), Guid.NewGuid(), main.DefaultBinId, 1, Date, "Missing item"));
        Assert.ThrowsAsync<StockBlockedException>(() => operations.Receive(Guid.NewGuid(), item.Id, Guid.NewGuid(), 1, Date, "Missing warehouse"));
        await Receive();
        main.Deactivate();
        await warehouses.SaveChangesAsync();
        Assert.ThrowsAsync<StockBlockedException>(() => Receive());
        Assert.ThrowsAsync<StockBlockedException>(() => operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, 1, Date, "Add"));
        await operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 3, Date, "Drain inactive stockroom");
        await operations.Issue(Guid.NewGuid(), item.Id, main.DefaultBinId, 1, Date, "Drain");
        await operations.Adjust(Guid.NewGuid(), item.Id, main.DefaultBinId, -1, Date, "Count");
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(5));
    }

    [Test]
    public async Task Authorization_applies_to_both_warehouses_and_idempotent_retries_and_reads()
    {
        var receipt = await Receive();
        permission.DeniedResource = main.DefaultBinId;
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Receive(receipt.Id, item.Id, main.DefaultBinId, 10, Date, "Opening receipt"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.OnHand(item.Id, main.DefaultBinId));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.History(receipt.Id));
        permission.DeniedResource = other.DefaultBinId;
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Transfer(Guid.NewGuid(), item.Id, main.DefaultBinId, other.DefaultBinId, 1, Date, "Move"));
        Assert.That(await stock.Movements.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Posted_records_and_stocking_units_are_immutable_and_master_deletion_is_restricted()
    {
        await Receive();
        var stored = await stock.Movements.SingleAsync();
        stock.Entry(stored).Property(m => m.Quantity).CurrentValue = 99;
        Assert.Throws<InvalidOperationException>(() => stock.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(() => stock.SaveChangesAsync());
        stock.ChangeTracker.Clear();
        stock.Remove(await stock.Movements.SingleAsync());
        Assert.Throws<InvalidOperationException>(() => stock.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(() => stock.SaveChangesAsync());
        stock.ChangeTracker.Clear();
        foreach (var sql in new[] { "UPDATE stock.movements SET quantity = 99", "DELETE FROM stock.movements", "TRUNCATE stock.movements" })
            Assert.ThrowsAsync<PostgresException>(() => stock.Database.ExecuteSqlRawAsync(sql));
        inventory.Entry(item).Property(i => i.StockingUnit).CurrentValue = "EA";
        Assert.Throws<InvalidOperationException>(() => inventory.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(() => inventory.SaveChangesAsync());
        inventory.ChangeTracker.Clear();
        Assert.ThrowsAsync<PostgresException>(() => inventory.Database.ExecuteSqlRawAsync("UPDATE inventory.items SET stocking_unit = 'EA'"));
        Assert.ThrowsAsync<PostgresException>(() => inventory.Database.ExecuteSqlRawAsync("DELETE FROM inventory.items"));
        Assert.ThrowsAsync<PostgresException>(() => warehouses.Database.ExecuteSqlRawAsync("DELETE FROM warehouse.warehouses WHERE warehouse_code = 'MAIN'"));
    }

    [Test]
    public async Task Renaming_masters_does_not_rewrite_history_or_balances()
    {
        var receipt = await Receive();
        item.ChangeNumber("RENAMED");
        main.ChangeCode("RENAMED");
        await inventory.SaveChangesAsync();
        await warehouses.SaveChangesAsync();
        var history = await operations.History(receipt.Id);
        Assert.That(history!.Evidence, Does.Contain("WIDGET").And.Contain("MAIN"));
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(10));
    }

    [Test]
    public async Task Backdated_movements_affect_current_on_hand_and_are_not_an_as_of_valuation_report()
    {
        await operations.Receive(Guid.NewGuid(), item.Id, main.DefaultBinId, 10, Date.AddDays(5), "Later receipt");
        await operations.Issue(Guid.NewGuid(), item.Id, main.DefaultBinId, 3, Date, "Earlier business date");
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(7));
    }

    [Test]
    public async Task Migrations_can_be_reversed_and_reapplied_and_backfill_existing_items_with_each()
    {
        // Only this uniquely named test database is changed. Drop dependent stock schema first.
        await stock.GetService<IMigrator>().MigrateAsync("0");
        await inventory.GetService<IMigrator>().MigrateAsync("20261019124018_InitialInventory");
        await inventory.Database.MigrateAsync();
        inventory.ChangeTracker.Clear();
        Assert.That((await inventory.Items.SingleAsync()).StockingUnit, Is.EqualTo("EA"));
        await stock.Database.MigrateAsync();
        await Receive();
        Assert.That(await operations.OnHand(item.Id, main.DefaultBinId), Is.EqualTo(10));
    }
}
