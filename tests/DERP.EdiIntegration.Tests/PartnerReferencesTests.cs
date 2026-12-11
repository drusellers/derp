using System.Text;
using DERP.Customers;
using DERP.EDI;
using DERP.Inventory;
using DERP.Migrations;
using DERP.OrderToCash;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.EdiIntegration.Tests;

public sealed partial class PartnerOperationsTests
{
    private async Task<(Guid Partner, Guid Customer, Guid Item, string Text)> ExternalSetup()
    {
        var setup = await ReceiptSetup();
        var parsed = X12Codec.Read(setup.Text);
        var number = parsed.Segments.Single(x => x.Tag == "PO1").Elements[6];
        await using var scope = provider.CreateAsyncScope();
        var item = await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Items.SingleAsync(x => x.Number == number);
        var partner = (await scope.ServiceProvider.GetRequiredService<PartnerOperations>().Get(setup.PartnerId))!;
        parsed.Segments.Single(x => x.Tag == "PO1").Elements[5] = "BP";
        parsed.Segments.Single(x => x.Tag == "PO1").Elements[6] = "ACME-BLUE-M";
        return (partner.Id, partner.CustomerId!.Value, item.Id, X12Codec.Write(parsed));
    }
    private async Task<PartnerItemReference> MapItem(Guid partner, Guid item, string qualifier = "BP", string external = "ACME-BLUE-M", bool active = true)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>().SaveItem(new(Guid.NewGuid(), partner, qualifier, external, item, active, Guid.Empty));
    }
    private async Task<Guid> ReceiveTransaction(string text) => (await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(text)))).Transactions.Single().Id;
    private async Task<(Guid Ship, Guid Bill)> CustomerLocations(Guid customer)
    {
        await using var source = NpgsqlDataSource.Create(connection);
        var addresses = new CustomerAddressOperations(source, TimeProvider.System, new Actor(), authorizer);
        var data = new CustomerAddressData("ACME STORE 42", "42 Shirt Street", null, "Austin", "TX", "78701", "US");
        var ship = new SaveCustomerAddress(Guid.NewGuid(), "STORE-42", data);
        var bill = new SaveCustomerAddress(Guid.NewGuid(), "ACME-BILL", data with { Name = "ACME BILLING" });
        await addresses.CreatePair(customer, bill, ship);
        return (ship.Id, bill.Id);
    }
    private async Task<PartnerLocationReference> MapLocation(Guid partner, Guid address, string role = "ST", string external = "0042")
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>().SaveLocation(new(Guid.NewGuid(), partner, role, "92", external, address, true, Guid.Empty));
    }
    private static string WithLocations(string text, bool bill = true, bool conflictingPostal = false)
    {
        var doc = X12Codec.Read(text);
        var at = doc.Segments.FindIndex(x => x.Tag == "PO1");
        var segments = new List<X12Segment> { new("N1", ["ST", "ACME STORE 42", "92", "0042"]) };
        if (conflictingPostal) segments.Add(new("N3", ["Different delivery street"]));
        if (bill) segments.Add(new("N1", ["BT", "ACME BILLING", "92", "BILL"]));
        doc.Segments.InsertRange(at, segments);
        var se = doc.Segments.Single(x => x.Tag == "SE");
        se.Elements[0] = (int.Parse(se.Elements[0]) + segments.Count).ToString();
        return X12Codec.Write(doc);
    }

    [Test]
    public async Task Unknown_external_item_is_resolved_by_retained_mapping_not_source_editing()
    {
        var setup = await ExternalSetup();
        var id = await ReceiveTransaction(setup.Text);
        var before = await TransactionDetail(id);
        var original = (await ReadDocument(before.Transaction.DocumentId)).Document.RawPayload;
        var missing = await Review(id);
        var diagnostic = missing.Diagnostics.Single();
        Assert.That(diagnostic.Code, Is.EqualTo("unknown-item-reference"));
        Assert.That(diagnostic.Reference, Is.EqualTo(new EdiReferenceContext("BP", "ACME-BLUE-M", LineNumber: "1")));
        Assert.That((await TransactionDetail(id)).Transaction.ProcessingStatus, Is.EqualTo("NeedsAttention"));
        var mapping = await MapItem(setup.Partner, setup.Item);
        Assert.That(mapping.CreatedBy, Is.EqualTo("edi-test")); Assert.That(mapping.Version, Is.Not.EqualTo(Guid.Empty));
        var ready = await Review(id);
        Assert.That(ready.Data!.Lines.Single().ItemId, Is.EqualTo(setup.Item));
        var result = await ProcessReviewed(id, ready.ReviewFingerprint!);
        Assert.That((await TransactionDetail(id)).Transaction.ResultResourceId, Is.EqualTo(result.ResourceId));
        Assert.That((await ReadDocument(before.Transaction.DocumentId)).Document.RawPayload, Is.EqualTo(original));
        await using var scope = provider.CreateAsyncScope();
        Assert.That((await scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>().Items(setup.Partner)).Single().Id, Is.EqualTo(mapping.Id));
    }

    [Test]
    public async Task Increment_two_business_receipts_remain_compatible_without_address_semantics()
    {
        var setup = await ReceiptSetup(); var id = await ReceiveTransaction(setup.Text); var review = (await Review(id)).Data!;
        static string Decimal(decimal value) => value.ToString("G29", System.Globalization.CultureInfo.InvariantCulture);
        // Frozen increment-2 serializer shape, independent of the current processor's body/address code.
        var segments = X12Codec.Read(setup.Text).Segments.Where(s => s.Tag is not ("ISA" or "IEA" or "GS" or "GE" or "ST" or "SE"))
            .Select(segment =>
            {
                var elements = segment.Elements.ToList();
                if (segment.Tag == "PO1") { elements[1] = Decimal(decimal.Parse(elements[1], System.Globalization.CultureInfo.InvariantCulture)); elements[3] = Decimal(decimal.Parse(elements[3], System.Globalization.CultureInfo.InvariantCulture)); }
                while (elements.Count > 0 && elements[^1] == "") elements.RemoveAt(elements.Count - 1);
                return new { segment.Tag, Elements = elements };
            });
        var oldFingerprint = Inbound850Operations.Hash(System.Text.Json.JsonSerializer.Serialize(new
        {
            Version = "850-business-v1", Segments = segments, review.CustomerId,
            Lines = review.Lines.Select(l => new { l.ItemId, l.StockingUnit, Quantity = Decimal(l.Quantity), UnitPrice = Decimal(l.UnitPrice) })
        }));
        Assert.That(review.BusinessFingerprint, Is.EqualTo(oldFingerprint));
        var partnerId = setup.PartnerId;
        var commandId = new Guid(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(
            new { partnerId, PurchaseOrderNumber = review.BusinessReference }))).AsSpan(0, 16));
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer);
        await sales.CreateImportedDraft(commandId, review.CustomerId, review.Date, review.BusinessReference, "edi-business-v1:" + oldFingerprint,
            review.Lines, (_, _) => Task.CompletedTask);
        var adopted = await ProcessReviewed(id, (await Review(id)).ReviewFingerprint!);
        Assert.That(adopted.ResourceId, Is.EqualTo(commandId)); Assert.That(adopted.Duplicate, Is.True);
    }

    [Test]
    public async Task Adding_an_explicit_mapping_invalidates_a_prior_direct_VP_review_even_for_the_same_item()
    {
        var setup = await ReceiptSetup();
        var id = await ReceiveTransaction(setup.Text);
        var review = await Review(id);
        var number = review.Data!.Lines.Single().ItemNumber;
        await MapItem(setup.PartnerId, review.Data.Lines.Single().ItemId, "VP", number);
        var stale = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(id, review.ReviewFingerprint!));
        Assert.That(stale!.Code, Is.EqualTo("stale-processing-review"));
        var refreshed = await Review(id);
        Assert.That(refreshed.Data!.BusinessFingerprint, Is.EqualTo(review.Data.BusinessFingerprint));
        Assert.That(refreshed.ReviewFingerprint, Is.Not.EqualTo(review.ReviewFingerprint));
        await ProcessReviewed(id, refreshed.ReviewFingerprint!);
    }

    [TestCase("VP")]
    [TestCase("BP")]
    [TestCase("UP")]
    [TestCase("VN")]
    public async Task Supported_external_qualifiers_resolve_exactly_without_assuming_internal_item_numbers(string qualifier)
    {
        var setup = await ExternalSetup();
        var external = qualifier == "UP" ? "000123456789" : " External-Item ";
        await MapItem(setup.Partner, setup.Item, qualifier, external);
        var text = setup.Text.Replace("*BP*ACME-BLUE-M", "*" + qualifier + "*" + external);
        Assert.That((await Review(await ReceiveTransaction(text))).Data!.Lines.Single().ItemId, Is.EqualTo(setup.Item));
        if (qualifier != "UP")
            Assert.That((await Review(await ReceiveTransaction(text.Replace(external, external.ToLowerInvariant())))).Diagnostics.Single().Code, Is.EqualTo("unknown-item-reference"));
    }

    [Test]
    public async Task Supplied_identifiers_must_agree_and_inactive_explicit_VP_does_not_fall_back()
    {
        var setup = await ExternalSetup();
        await MapItem(setup.Partner, setup.Item);
        Guid other;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var item = new Item("OTHER-" + Guid.NewGuid().ToString("N")[..8], "Other shirt", 10);
            db.Add(item); await db.SaveChangesAsync(); other = item.Id;
        }
        await MapItem(setup.Partner, other, "UP", "123456789012");
        var conflict = await Review(await ReceiveTransaction(setup.Text.Replace("*BP*ACME-BLUE-M", "*BP*ACME-BLUE-M*UP*123456789012")));
        Assert.That(conflict.Diagnostics.Single().Code, Is.EqualTo("conflicting-item-references"));
        var direct = await ReceiptSetup();
        var doc = X12Codec.Read(direct.Text); var number = doc.Segments.Single(x => x.Tag == "PO1").Elements[6];
        await using var lookup = provider.CreateAsyncScope();
        var directItem = await lookup.ServiceProvider.GetRequiredService<InventoryDbContext>().Items.SingleAsync(i => i.Number == number);
        await MapItem(direct.PartnerId, directItem.Id, "VP", number, false);
        Assert.That((await Review(await ReceiveTransaction(direct.Text))).Diagnostics.Single().Code, Is.EqualTo("inactive-item-reference"));
    }

    [Test]
    public async Task Concurrent_reviewed_mapped_location_orders_create_one_draft()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var addresses = await CustomerLocations(setup.Customer); await MapLocation(setup.Partner, addresses.Ship);
        var text = WithLocations(setup.Text, bill: false);
        var ids = new[] { await ReceiveTransaction(text), await ReceiveTransaction(text.Replace("000000001", "000000002")) };
        var reviews = await Task.WhenAll(ids.Select(Review));
        var results = await Task.WhenAll(ids.Select((id, index) => ProcessReviewed(id, reviews[index].ReviewFingerprint!)));
        Assert.That(results.Select(x => x.ResourceId).Distinct().ToArray(), Has.Length.EqualTo(1));
        Assert.That(results.Count(x => x.Duplicate), Is.EqualTo(1));
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await db.SalesOrders.CountAsync(x => x.CustomerId == setup.Customer), Is.EqualTo(1));
        Assert.That((await db.SalesOrders.SingleAsync(x => x.CustomerId == setup.Customer)).ShipToId, Is.EqualTo(addresses.Ship));
    }

    [Test]
    public async Task Concurrent_reference_updates_are_version_fenced()
    {
        var setup = await ExternalSetup(); var map = await MapItem(setup.Partner, setup.Item, active: false);
        async Task<bool> Activate()
        {
            await using var scope = provider.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>().SaveItem(new(map.Id, setup.Partner, "BP", "ACME-BLUE-M", setup.Item, true, map.Version));
                return true;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.That((await Task.WhenAll(Activate(), Activate())).Count(x => x), Is.EqualTo(1));
    }

    [Test]
    public async Task Customer_locations_are_resolved_reviewed_and_captured_with_the_sales_draft()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var addresses = await CustomerLocations(setup.Customer);
        var id = await ReceiveTransaction(WithLocations(setup.Text));
        var unknown = await Review(id);
        Assert.That(unknown.Diagnostics.Single().Code, Is.EqualTo("unknown-bill-to-reference"));
        Assert.That(unknown.Diagnostics.Single().Reference!.LocationRole, Is.EqualTo("BT"));
        var billMap = await MapLocation(setup.Partner, addresses.Bill, "BT", "BILL");
        Assert.That((await Review(id)).Diagnostics.Single().Code, Is.EqualTo("unknown-ship-to-reference"));
        var shipMap = await MapLocation(setup.Partner, addresses.Ship);
        var ready = await Review(id);
        Assert.That(ready.Data!.Addresses!.ShipTo!.Address.Line1, Is.EqualTo("42 Shirt Street"));
        Assert.That(ready.Data.ReferenceEvidence!.Select(e => e.Id), Does.Contain(billMap.Id).And.Contain(shipMap.Id));
        Assert.That(ready.Data.ReferenceEvidence!.Single(e => e.Id == shipMap.Id).Version, Is.EqualTo(shipMap.Version));
        Assert.That(ready.Data.ReferenceEvidence!.All(e => e.TargetVersion != Guid.Empty), Is.True);
        var result = await ProcessReviewed(id, ready.ReviewFingerprint!);
        await using (var evidenceScope = provider.CreateAsyncScope())
        {
            var history = await evidenceScope.ServiceProvider.GetRequiredService<EdiDbContext>().ProcessingAttempts
                .Where(a => a.TransactionId == id).Select(a => a.Diagnostics).ToListAsync();
            Assert.That(history.Any(json => json.Contains("ReferenceEvidence") && json.Contains(shipMap.Version.ToString())), Is.True);
        }
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var order = await db.SalesOrders.SingleAsync(x => x.Id == result.ResourceId);
        Assert.Multiple(() =>
        {
            Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft)); Assert.That(order.ShipToId, Is.EqualTo(addresses.Ship));
            Assert.That(order.BillToId, Is.EqualTo(addresses.Bill)); Assert.That(order.ShipToSnapshotJson, Does.Contain("42 Shirt Street"));
            Assert.That(order.BillToSnapshotJson, Does.Contain("ACME BILLING")); Assert.That(order.CurrentTaxCalculationId, Is.Null);
            Assert.That(order.CurrentFreightCalculationId, Is.Null); Assert.That(order.ShippingAmount, Is.Zero);
        });
        var retransmission = await ReceiveTransaction(WithLocations(setup.Text.Replace("000000001", "000000123")));
        var duplicate = await ProcessReviewed(retransmission, (await Review(retransmission)).ReviewFingerprint!);
        Assert.That(duplicate.ResourceId, Is.EqualTo(result.ResourceId)); Assert.That(duplicate.Duplicate, Is.True);
    }

    [Test]
    public async Task Location_and_postal_ownership_are_enforced_and_address_changes_invalidate_review()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var addresses = await CustomerLocations(setup.Customer);
        var another = await ExternalSetup(); var foreign = await CustomerLocations(another.Customer);
        Assert.ThrowsAsync<ArgumentException>(() => MapLocation(setup.Partner, foreign.Ship));
        await MapLocation(setup.Partner, addresses.Ship);
        var id = await ReceiveTransaction(WithLocations(setup.Text, bill: false));
        var review = await Review(id);
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
            var ship = await db.ShipTos.SingleAsync(x => x.Id == addresses.Ship);
            ship.Update(ship.Code, ship.Address() with { Line1 = "Updated reviewed street" }, true); await db.SaveChangesAsync();
        }
        var stale = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(id, review.ReviewFingerprint!));
        Assert.That(stale!.Code, Is.EqualTo("stale-processing-review"));
        var fresh = await Review(id);
        var result = await ProcessReviewed(id, fresh.ReviewFingerprint!);
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That((await sales.SalesOrders.SingleAsync(x => x.Id == result.ResourceId)).ShipToSnapshotJson, Does.Contain("Updated reviewed street"));
        var differentPo = setup.Text.Replace("CUSTOMER-PO-1", "POSTAL-CONFLICT");
        Assert.That((await Review(await ReceiveTransaction(WithLocations(differentPo, bill: false, conflictingPostal: true)))).Diagnostics.Single().Code,
            Is.EqualTo("conflicting-location-instructions"));
    }

    private sealed class DenyImportedDelivery : DERP.Abstractions.IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid id, CancellationToken ct = default) => Task.FromResult(operation != "SetOrderDelivery"); }

    [Test]
    public async Task Address_capture_authorization_failure_rolls_back_the_provisional_EDI_result_and_event()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var addresses = await CustomerLocations(setup.Customer); await MapLocation(setup.Partner, addresses.Ship);
        var id = await ReceiveTransaction(WithLocations(setup.Text, bill: false)); var review = await Review(id);
        await using var scope = provider.CreateAsyncScope(); await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), new DenyImportedDelivery());
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => scope.ServiceProvider.GetRequiredService<EdiProcessingOperations>().Process(sales, id, new(review.ReviewFingerprint!, true)));
        var failed = await TransactionDetail(id);
        Assert.That(failed.Transaction.ResultResourceId, Is.Null); Assert.That(failed.Transaction.ProcessingStatus, Is.EqualTo("NeedsAttention"));
        Assert.That(failed.Attempts.First().Outcome, Is.EqualTo("Failed"));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", id), Is.Zero);
        Assert.That(await EventCount(EdiEvents.TransactionFailed, "transactionId", id), Is.EqualTo(1));
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await db.SalesOrders.AnyAsync(x => x.CustomerId == setup.Customer), Is.False);
        await ProcessReviewed(id, (await Review(id)).ReviewFingerprint!);
    }

    [Test]
    public async Task Bill_to_only_is_captured_without_inventing_a_ship_to_or_tax_calculation()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var addresses = await CustomerLocations(setup.Customer); await MapLocation(setup.Partner, addresses.Bill, "BT", "BILL");
        var doc = X12Codec.Read(setup.Text); doc.Segments.Insert(4, new("N1", ["BT", "ACME BILLING", "92", "BILL"]));
        doc.Segments.Single(x => x.Tag == "SE").Elements[0] = "6";
        var id = await ReceiveTransaction(X12Codec.Write(doc)); var review = await Review(id);
        var result = await ProcessReviewed(id, review.ReviewFingerprint!);
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var order = await db.SalesOrders.SingleAsync(x => x.Id == result.ResourceId);
        Assert.That(order.BillToId, Is.EqualTo(addresses.Bill)); Assert.That(order.ShipToId, Is.Null); Assert.That(order.TaxRequired, Is.False);
    }

    [Test]
    public async Task Mapping_identity_versions_uniqueness_retention_and_customer_FKs_are_durable()
    {
        var setup = await ExternalSetup(); var map = await MapItem(setup.Partner, setup.Item);
        await using var scope = provider.CreateAsyncScope();
        var operations = scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>();
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => operations.SaveItem(new(map.Id, setup.Partner, "BP", "ACME-BLUE-M", setup.Item, false, Guid.NewGuid())));
        var disabled = await operations.SaveItem(new(map.Id, setup.Partner, "BP", "ACME-BLUE-M", setup.Item, false, map.Version));
        Assert.That(disabled.Version, Is.Not.EqualTo(map.Version));
        Assert.ThrowsAsync<ArgumentException>(() => operations.SaveItem(new(map.Id, setup.Partner, "BP", "REASSIGNED", setup.Item, false, disabled.Version)));
        Assert.ThrowsAsync<DbUpdateException>(() => MapItem(setup.Partner, setup.Item));
        var locations = await CustomerLocations(setup.Customer); var location = await MapLocation(setup.Partner, locations.Ship);
        var other = await ExternalSetup(); var foreign = await CustomerLocations(other.Customer);
        await using var sql = new NpgsqlConnection(connection); await sql.OpenAsync();
        async Task Mutate(string statement)
        {
            await using var command = new NpgsqlCommand(statement, sql);
            command.Parameters.AddWithValue("item", map.Id); command.Parameters.AddWithValue("location", location.Id);
            command.Parameters.AddWithValue("foreign", foreign.Ship); command.Parameters.AddWithValue("customer", other.Customer);
            await command.ExecuteNonQueryAsync();
        }
        Assert.ThrowsAsync<PostgresException>(() => Mutate("DELETE FROM edi.partner_item_references WHERE id = @item"));
        Assert.ThrowsAsync<PostgresException>(() => Mutate("UPDATE edi.partner_item_references SET external_identifier = 'CHANGED' WHERE id = @item"));
        Assert.ThrowsAsync<PostgresException>(() => Mutate("UPDATE edi.partner_location_references SET ship_to_id = @foreign WHERE id = @location"));
        Assert.ThrowsAsync<PostgresException>(() => Mutate("UPDATE edi.partner_location_references SET ship_to_id = @foreign, customer_id = @customer WHERE id = @location"));
        Assert.ThrowsAsync<PostgresException>(() => Mutate("DELETE FROM customers.ship_tos WHERE id IN (SELECT ship_to_id FROM edi.partner_location_references WHERE id = @location)"));
    }

    [Test]
    public async Task Ambiguous_partner_requires_explicit_valid_agreement_and_retains_the_resolution()
    {
        var setup = await ExternalSetup();
        await using var scope = provider.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        var customer = new Customer("AMB-" + Guid.NewGuid().ToString("N")[..8], "Other customer"); customers.Add(customer); await customers.SaveChangesAsync();
        var partners = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var first = (await partners.Get(setup.Partner))!;
        await partners.SaveCustomer(first.Profile() with { Id = Guid.NewGuid(), Code = "AMB-" + Guid.NewGuid().ToString("N")[..8] }, Guid.Empty, customer.Id, true, customers);
        var id = await ReceiveTransaction(setup.Text);
        Assert.That((await Review(id)).Diagnostics.Single().Code, Is.EqualTo("ambiguous-trading-partner"));
        var operations = scope.ServiceProvider.GetRequiredService<EdiProcessingOperations>();
        var wrong = await ExternalSetup();
        var invalid = Assert.ThrowsAsync<EdiProcessingException>(() => operations.ResolvePartner(id, wrong.Partner, true));
        Assert.That(invalid!.Code, Is.EqualTo("trading-partner-agreement-mismatch"));
        await operations.ResolvePartner(id, setup.Partner, true);
        var detail = await TransactionDetail(id);
        Assert.That(detail.Transaction.PartnerId, Is.EqualTo(setup.Partner));
        Assert.That(detail.Attempts.First().ProcessorKey, Is.EqualTo("partner-resolution"));
        Assert.That(detail.Attempts.First().Actor, Is.EqualTo("edi-test"));
        await MapItem(setup.Partner, setup.Item);
        await ProcessReviewed(id, (await Review(id)).ReviewFingerprint!);
    }

    [Test]
    public async Task Dashboard_counts_only_committed_state_and_latest_retained_reference_blockers()
    {
        await using var scope = provider.CreateAsyncScope();
        var operations = scope.ServiceProvider.GetRequiredService<EdiWorkspaceOperations>();
        var before = await operations.Metrics();
        var setup = await ExternalSetup(); var id = await ReceiveTransaction(setup.Text); await Review(id);
        var attention = await operations.Metrics();
        Assert.That(attention.DocumentsToday, Is.EqualTo(before.DocumentsToday + 1));
        Assert.That(attention.UnresolvedItems, Is.EqualTo(before.UnresolvedItems + 1));
        Assert.That((await operations.Attention()).Select(x => x.TransactionId), Does.Contain(id));
        Assert.That((await operations.Recent()).Select(x => x.TransactionId), Does.Contain(id));
        await MapItem(setup.Partner, setup.Item); await ProcessReviewed(id, (await Review(id)).ReviewFingerprint!);
        var after = await operations.Metrics();
        Assert.That(after.UnresolvedItems, Is.EqualTo(before.UnresolvedItems));
        Assert.That(after.Processed, Is.EqualTo(before.Processed + 1));
        Assert.That(after.Volume.Sum(x => x.Count), Is.EqualTo(before.Volume.Sum(x => x.Count) + 1));
    }

    [Test]
    public async Task Acme_shirt_business_demonstrates_receive_resolve_review_draft_lineage_reenvelope_and_conflict()
    {
        var setup = await ExternalSetup();
        await using var scope = provider.CreateAsyncScope();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        (await inventory.Items.SingleAsync(x => x.Id == setup.Item)).Rename("Blue shirt — medium");
        var blueLarge = new Item("SHIRT-BLUE-L", "Blue shirt — large", 15);
        var green = new Item("SHIRT-GREEN-M", "Green shirt — medium", 16.50m);
        inventory.AddRange(blueLarge, green); await inventory.SaveChangesAsync();
        var customers = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
        (await customers.Customers.SingleAsync(x => x.Id == setup.Customer)).Rename("ACME Shirts"); await customers.SaveChangesAsync();
        var partners = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var partner = (await partners.Get(setup.Partner))!;
        partner = await partners.SaveCustomer(partner.Profile() with { Code = "ACME-SHIRTS", Name = "ACME shirt agreement" }, partner.Version, setup.Customer, true, customers);
        var addresses = await CustomerLocations(setup.Customer);
        await MapLocation(setup.Partner, addresses.Ship); await MapLocation(setup.Partner, addresses.Bill, "BT", "BILL");
        await MapItem(setup.Partner, green.Id, "UP", "000123456789");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        var document = X12Codec.Read(await File.ReadAllTextAsync(Path.Combine(root!.FullName, "test-data/edi/acme-shirts-850.x12")));
        document.Segments[0].Elements[5] = partner.Agreement.RemoteInterchangeId.PadRight(15);
        document.Segments.Single(x => x.Tag == "GS").Elements[1] = partner.Agreement.RemoteApplicationId;
        var sourceText = X12Codec.Write(document);
        var id = await ReceiveTransaction(sourceText);
        var unresolved = await Review(id);
        Assert.That(unresolved.Diagnostics.Single().Reference!.ExternalIdentifier, Is.EqualTo("ACME-BLUE-M"));
        await MapItem(setup.Partner, setup.Item);
        var review = await Review(id);
        Assert.That(review.Data!.CustomerLabel, Does.Contain("ACME Shirts"));
        Assert.That(review.Data.Lines.Select(l => l.Quantity), Is.EqualTo(new[] { 10m, 5m, 8m }));
        Assert.That(review.Data.Addresses!.ShipTo!.Code, Is.EqualTo("STORE-42"));
        var created = await ProcessReviewed(id, review.ReviewFingerprint!);
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var order = await sales.SalesOrders.Include(x => x.Lines).SingleAsync(x => x.Id == created.ResourceId);
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft)); Assert.That(order.Lines, Has.Count.EqualTo(3));
        Assert.That(order.ShipToId, Is.EqualTo(addresses.Ship)); Assert.That(order.BillToId, Is.EqualTo(addresses.Bill));
        Assert.That((await scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().ForSalesOrder(order.Id)).Select(x => x.TransactionId), Does.Contain(id));
        var detail = await TransactionDetail(id);
        Assert.That(detail.Attempts.Select(a => a.Outcome), Does.Contain("NeedsAttention").And.Contain("Processed"));
        Assert.That((await ReadDocument(detail.Transaction.DocumentId)).Document.RawPayload, Is.EqualTo(Encoding.UTF8.GetBytes(sourceText)));
        var again = await ReceiveTransaction(sourceText.Replace("000000001", "000000099").Replace("*0001~", "*0099~"));
        var associated = await ProcessReviewed(again, (await Review(again)).ReviewFingerprint!);
        Assert.That(associated.ResourceId, Is.EqualTo(order.Id)); Assert.That(associated.Duplicate, Is.True);
        var changed = await ReceiveTransaction(sourceText.Replace("*10*EA*15.00", "*11*EA*15.00"));
        Assert.That((await Review(changed)).Diagnostics.Single().Code, Is.EqualTo("business-content-conflict"));
        Assert.That(await sales.SalesOrders.CountAsync(x => x.CustomerId == setup.Customer), Is.EqualTo(1));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == order.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Reference_lookups_are_isolated_by_the_real_company_database()
    {
        var setup = await ExternalSetup(); await MapItem(setup.Partner, setup.Item);
        var otherConnection = new NpgsqlConnectionStringBuilder(connection) { Database = "derp_edi_refs_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        var contexts = ModuleContexts.CreateAll(otherConnection);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            var db = contexts.OfType<EdiDbContext>().Single();
            var partners = new PartnerOperations(db, contexts.OfType<DERP.Vendors.VendorsDbContext>().Single(), authorizer);
            var references = new PartnerReferenceOperations(db, partners, contexts.OfType<InventoryDbContext>().Single(), contexts.OfType<CustomersDbContext>().Single());
            Assert.ThrowsAsync<KeyNotFoundException>(() => references.Items(setup.Partner));
            Assert.That(await db.ItemReferences.AnyAsync(), Is.False);
            var metrics = await new EdiWorkspaceOperations(db, partners, TimeProvider.System).Metrics();
            Assert.That(metrics.DocumentsToday, Is.Zero); Assert.That(metrics.Processed, Is.Zero); Assert.That(metrics.Volume, Is.Empty);
        }
        finally
        {
            await contexts.OfType<EdiDbContext>().Single().Database.EnsureDeletedAsync();
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    [Test]
    public async Task Reference_and_workspace_permissions_are_required_independently_of_processing_permission()
    {
        var setup = await ExternalSetup();
        authorizer.Allowed = false;
        try
        {
            await using var scope = provider.CreateAsyncScope();
            var references = scope.ServiceProvider.GetRequiredService<PartnerReferenceOperations>();
            var workspace = scope.ServiceProvider.GetRequiredService<EdiWorkspaceOperations>();
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => references.Items(setup.Partner));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => references.Locations(setup.Partner));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => references.SaveItem(new(Guid.NewGuid(), setup.Partner, "BP", "ACME-BLUE-M", setup.Item, true, Guid.Empty)));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => workspace.Metrics());
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => workspace.Attention());
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => workspace.Recent());
        }
        finally { authorizer.Allowed = true; }
    }
}
