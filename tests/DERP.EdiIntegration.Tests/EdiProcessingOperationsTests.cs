using System.Text;
using DERP.EDI;
using DERP.Migrations;
using DERP.OrderToCash;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.EdiIntegration.Tests;

public sealed partial class PartnerOperationsTests
{
    private async Task<(Guid Id, string Text)> ProcessingSetup()
    {
        var setup = await ReceiptSetup();
        var document = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text)));
        return (document.Transactions.Single().Id, setup.Text);
    }

    private async Task<EdiProcessingPreview> Review(Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EdiProcessingOperations>().Preview(id);
    }

    private async Task<EdiProcessingResult> ProcessReviewed(Guid id, string fingerprint)
    {
        await using var scope = provider.CreateAsyncScope();
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer,
            eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        return await scope.ServiceProvider.GetRequiredService<EdiProcessingOperations>().Process(sales, id, new(fingerprint, true));
    }

    private async Task<EdiTransactionDetail> TransactionDetail(Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().GetTransaction(id))!;
    }

    private async Task<long> EventCount(string type, string property, Guid id)
    {
        await using var sql = new NpgsqlConnection(connection); await sql.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM events.event WHERE type = @type AND envelope->'data'->>@property = @id", sql);
        command.Parameters.AddWithValue("type", type); command.Parameters.AddWithValue("property", property); command.Parameters.AddWithValue("id", id.ToString());
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Test]
    public async Task Retained_850_review_creates_only_a_draft_and_atomically_links_history_and_events()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        Assert.That(review.Diagnostics, Is.Empty);
        Assert.That(review.Data!.Lines, Has.Count.EqualTo(1));
        Assert.That(review.ReviewFingerprint, Is.Not.Empty);
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ProcessingStatus, Is.EqualTo("ReadyForReview"));
        var result = await ProcessReviewed(setup.Id, review.ReviewFingerprint!);
        var detail = await TransactionDetail(setup.Id);
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var order = await sales.SalesOrders.Include(x => x.Lines).SingleAsync(x => x.Id == result.ResourceId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Duplicate, Is.False);
            Assert.That(order.Status, Is.EqualTo(OrderStatus.Draft));
            Assert.That(order.CustomerPurchaseOrderNumber, Is.EqualTo("CUSTOMER-PO-1"));
            Assert.That(order.Lines.Single().Quantity, Is.EqualTo(2.3456m));
            Assert.That(order.ShipToId, Is.Null);
            Assert.That(detail.Transaction.ProcessingStatus, Is.EqualTo("Processed"));
            Assert.That(detail.Transaction.ResultResourceId, Is.EqualTo(order.Id));
            Assert.That(detail.Transaction.ReviewFingerprint, Is.Null);
            Assert.That(detail.Attempts.First().Outcome, Is.EqualTo("Processed"));
            Assert.That(detail.Attempts.First().Diagnostics, Does.Contain(review.ReviewFingerprint));
        });
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == order.Id), Is.EqualTo(1));
        Assert.That(await EventCount(EdiEvents.DocumentReceived, "documentId", detail.Transaction.DocumentId), Is.EqualTo(1));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.EqualTo(1));
        Assert.That((await ProcessReviewed(setup.Id, review.ReviewFingerprint!)).ResourceId, Is.EqualTo(order.Id));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.EqualTo(1));
        await using var sql = new NpgsqlConnection(connection); await sql.OpenAsync();
        await using var rewrite = new NpgsqlCommand("UPDATE edi.transactions SET business_fingerprint = repeat('0', 64) WHERE id = @id", sql);
        rewrite.Parameters.AddWithValue("id", setup.Id);
        Assert.ThrowsAsync<PostgresException>(async () => await rewrite.ExecuteNonQueryAsync());
        await using var envelope = new NpgsqlCommand("SELECT envelope::text FROM events.event WHERE type = @type AND envelope->'data'->>'documentId' = @document", sql);
        envelope.Parameters.AddWithValue("type", EdiEvents.DocumentReceived); envelope.Parameters.AddWithValue("document", detail.Transaction.DocumentId.ToString());
        Assert.That((string)(await envelope.ExecuteScalarAsync())!, Does.Not.Contain("rawPayload").And.Not.Contain("ISA*"));
    }

    [Test]
    public async Task New_envelopes_and_identical_retransmissions_associate_the_existing_business_order()
    {
        var setup = await ProcessingSetup();
        var firstReview = await Review(setup.Id);
        var first = await ProcessReviewed(setup.Id, firstReview.ReviewFingerprint!);
        var changedEnvelope = setup.Text.Replace("000000001", "000000009").Replace("*0001~", "*0009~");
        var secondDocument = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(changedEnvelope)));
        var secondId = secondDocument.Transactions.Single().Id;
        var secondReview = await Review(secondId);
        Assert.That(secondReview.Data!.BusinessFingerprint, Is.EqualTo(firstReview.Data!.BusinessFingerprint));
        Assert.That(secondReview.Data.SourceFingerprint, Is.Not.EqualTo(firstReview.Data.SourceFingerprint));
        Assert.That(secondReview.Diagnostics.Select(x => x.Code), Does.Contain("duplicate-business-transaction"));
        var second = await ProcessReviewed(secondId, secondReview.ReviewFingerprint!);
        Assert.That(second.ResourceId, Is.EqualTo(first.ResourceId));
        Assert.That(second.Duplicate, Is.True);
        var thirdDocument = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text)));
        var thirdId = thirdDocument.Transactions.Single().Id;
        var thirdReview = await Review(thirdId);
        Assert.That((await ProcessReviewed(thirdId, thirdReview.ReviewFingerprint!)).ResourceId, Is.EqualTo(first.ResourceId));
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == first.ResourceId), Is.EqualTo(1));
    }

    [Test]
    public async Task Changed_business_content_is_a_reviewable_conflict_not_a_sales_edit()
    {
        var setup = await ProcessingSetup();
        var reviewed = await Review(setup.Id);
        var first = await ProcessReviewed(setup.Id, reviewed.ReviewFingerprint!);
        var changed = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("10.1234", "11.1234"))));
        var changedId = changed.Transactions.Single().Id;
        var conflict = await Review(changedId);
        Assert.That(conflict.Diagnostics.Select(x => x.Code), Does.Contain("business-content-conflict"));
        Assert.That(conflict.ReviewFingerprint, Is.Null);
        Assert.That(conflict.ExistingOrderId, Is.EqualTo(first.ResourceId));
        Assert.That((await TransactionDetail(changedId)).Transaction.ProcessingStatus, Is.EqualTo("NeedsAttention"));
        var blocked = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(changedId, reviewed.ReviewFingerprint!));
        Assert.That(blocked!.Code, Is.EqualTo("stale-processing-review"));
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == first.ResourceId), Is.EqualTo(1));
    }

    [Test]
    public async Task Concurrent_receipts_of_one_business_PO_create_at_most_one_sales_order()
    {
        var setup = await ProcessingSetup();
        var another = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("000000001", "000000007"))));
        var ids = new[] { setup.Id, another.Transactions.Single().Id };
        var reviews = await Task.WhenAll(ids.Select(Review));
        var results = await Task.WhenAll(ids.Select((id, index) => ProcessReviewed(id, reviews[index].ReviewFingerprint!)));
        Assert.That(results.Select(x => x.ResourceId).Distinct().ToArray(), Has.Length.EqualTo(1));
        Assert.That(results.Count(x => !x.Duplicate), Is.EqualTo(1));
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == results[0].ResourceId), Is.EqualTo(1));
    }

    [Test]
    public async Task Partner_configuration_changes_invalidate_the_review_without_creating_an_order()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        var detail = await TransactionDetail(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        var partners = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var partner = (await partners.Get(detail.Transaction.PartnerId!.Value))!;
        await partners.SaveCustomer(partner.Profile() with { Name = partner.Name + " changed" }, partner.Version,
            partner.CustomerId!.Value, true, scope.ServiceProvider.GetRequiredService<DERP.Customers.CustomersDbContext>());
        var stale = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(setup.Id, review.ReviewFingerprint!));
        Assert.That(stale!.Code, Is.EqualTo("stale-processing-review"));
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ResultResourceId, Is.Null);
        var fresh = await Review(setup.Id);
        Assert.That(fresh.ReviewFingerprint, Is.Not.EqualTo(review.ReviewFingerprint));
        await ProcessReviewed(setup.Id, fresh.ReviewFingerprint!);
    }

    [Test]
    public async Task Item_changes_invalidate_review_and_unknown_units_and_items_have_owned_diagnostics()
    {
        var setup = await ProcessingSetup();
        var reviewed = await Review(setup.Id);
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DERP.Inventory.InventoryDbContext>();
            var item = await db.Items.SingleAsync(x => x.Id == reviewed.Data!.Lines.Single().ItemId);
            item.Rename(item.Name + " changed"); await db.SaveChangesAsync();
        }
        var stale = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(setup.Id, reviewed.ReviewFingerprint!));
        Assert.That(stale!.Code, Is.EqualTo("stale-processing-review"));
        var refreshed = await Review(setup.Id);
        Assert.That(refreshed.ReviewFingerprint, Is.Not.EqualTo(reviewed.ReviewFingerprint));
        Assert.That((await ProcessReviewed(setup.Id, refreshed.ReviewFingerprint!)).ResourceId, Is.Not.EqualTo(Guid.Empty));
        var badUnit = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("CUSTOMER-PO-1", "UNIT-PO").Replace("*EA*", "*KG*"))));
        Assert.That((await Review(badUnit.Transactions.Single().Id)).Diagnostics.Select(x => x.Code), Does.Contain("unit-of-measure-mismatch"));
        var parsed = X12Codec.Read(setup.Text);
        parsed.Segments.Single(x => x.Tag == "PO1").Elements[6] = "UNKNOWN-EXTERNAL";
        parsed.Segments.Single(x => x.Tag == "BEG").Elements[2] = "MISSING-PO";
        var missing = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(X12Codec.Write(parsed))));
        Assert.That((await Review(missing.Transactions.Single().Id)).Diagnostics.Select(x => x.Code), Does.Contain("unknown-item-reference"));
    }

    [Test]
    public async Task Failed_sales_insert_rolls_back_success_linkage_and_event_but_retains_failure_and_allows_reviewed_retry()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        await using var sql = new NpgsqlConnection(connection); await sql.OpenAsync();
        await using (var create = new NpgsqlCommand("""
            CREATE FUNCTION edi.test_sales_failure() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'injected transient failure' USING ERRCODE = '08006'; END $$;
            CREATE TRIGGER test_sales_failure BEFORE INSERT ON sales.sales_orders FOR EACH ROW EXECUTE FUNCTION edi.test_sales_failure();
            """, sql)) await create.ExecuteNonQueryAsync();
        try
        {
            var failure = Assert.ThrowsAsync<EdiProcessingException>(() => ProcessReviewed(setup.Id, review.ReviewFingerprint!));
            Assert.That(failure!.Code, Is.EqualTo("transient-processing-failure"));
        }
        finally
        {
            await using var drop = new NpgsqlCommand("DROP TRIGGER test_sales_failure ON sales.sales_orders; DROP FUNCTION edi.test_sales_failure();", sql);
            await drop.ExecuteNonQueryAsync();
        }
        var failed = await TransactionDetail(setup.Id);
        Assert.That(failed.Transaction.ProcessingStatus, Is.EqualTo("Failed"));
        Assert.That(failed.Transaction.ResultResourceId, Is.Null);
        Assert.That(failed.Attempts.First().Outcome, Is.EqualTo("Failed"));
        Assert.That(failed.Attempts.First().Diagnostics, Does.Contain("transient-processing-failure"));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.Zero);
        Assert.That(await EventCount(EdiEvents.TransactionFailed, "transactionId", setup.Id), Is.EqualTo(1));
        await using var sales = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var commandId = new Guid(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(
            System.Text.Json.JsonSerializer.Serialize(new { partnerId = failed.Transaction.PartnerId!.Value, PurchaseOrderNumber = "CUSTOMER-PO-1" }))).AsSpan(0, 16));
        Assert.That(await sales.SalesOrders.AnyAsync(x => x.Id == commandId), Is.False);
        Assert.That(await sales.Operations.AnyAsync(x => x.Id == commandId), Is.False);
        var fresh = await Review(setup.Id);
        Assert.That((await ProcessReviewed(setup.Id, fresh.ReviewFingerprint!)).ResourceId, Is.EqualTo(commandId));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Lost_invocation_attempt_is_retained_as_interrupted_before_a_fresh_review()
    {
        var setup = await ProcessingSetup();
        await Review(setup.Id);
        var attemptId = Guid.NewGuid();
        await using var sql = new NpgsqlConnection(connection); await sql.OpenAsync();
        await using (var interrupt = new NpgsqlCommand("""
            UPDATE edi.transactions SET processing_status = 'Processing' WHERE id = @id;
            INSERT INTO edi.processing_attempts (id, transaction_id, attempt_number, started_at, actor, processor_key, processor_version, outcome, diagnostics)
            SELECT @attempt, @id, max(attempt_number) + 1, now(), 'edi-test', 'inbound-850', '1', 'Started', '[]'::jsonb
            FROM edi.processing_attempts WHERE transaction_id = @id;
            """, sql))
        { interrupt.Parameters.AddWithValue("id", setup.Id); interrupt.Parameters.AddWithValue("attempt", attemptId); await interrupt.ExecuteNonQueryAsync(); }
        var fresh = await Review(setup.Id);
        Assert.That(fresh.ReviewFingerprint, Is.Not.Null);
        var detail = await TransactionDetail(setup.Id);
        var interrupted = detail.Attempts.Single(x => x.Id == attemptId);
        Assert.That(interrupted.Outcome, Is.EqualTo("Interrupted"));
        Assert.That(interrupted.Diagnostics, Does.Contain("processing-interrupted"));
        Assert.That(await EventCount(EdiEvents.TransactionFailed, "transactionId", setup.Id), Is.EqualTo(1));
        await ProcessReviewed(setup.Id, fresh.ReviewFingerprint!);
        Assert.That((await TransactionDetail(setup.Id)).Attempts.Single(x => x.Id == attemptId).Outcome, Is.EqualTo("Interrupted"));
    }

    [Test]
    public async Task Exact_legacy_receipt_can_be_associated_without_rewriting_its_fingerprint_or_actor()
    {
        var setup = await ProcessingSetup();
        var detail = await TransactionDetail(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<Inbound850Operations>();
        var legacyPreview = await imports.Preview(detail.Transaction.PartnerId!.Value, setup.Text);
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer,
            eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var legacyId = await imports.Create(sales, detail.Transaction.PartnerId.Value, setup.Text, legacyPreview.ReviewFingerprint);
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        var before = (await db.Operations.AsNoTracking().SingleAsync(x => x.Id == legacyId)).Request;
        var review = await Review(setup.Id);
        Assert.That(review.ExistingOrderId, Is.EqualTo(legacyId));
        var result = await ProcessReviewed(setup.Id, review.ReviewFingerprint!);
        Assert.That(result.ResourceId, Is.EqualTo(legacyId)); Assert.That(result.Duplicate, Is.True);
        Assert.That((await db.Operations.AsNoTracking().SingleAsync(x => x.Id == legacyId)).Request, Is.EqualTo(before));
        Assert.That(before, Does.Not.Contain("edi-business-v1:"));
    }

    [Test]
    public async Task An_edited_cancelled_order_is_associated_never_recreated()
    {
        var setup = await ProcessingSetup();
        var first = await ProcessReviewed(setup.Id, (await Review(setup.Id)).ReviewFingerprint!);
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer,
            eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        await sales.CancelOrder(Guid.NewGuid(), first.ResourceId, "cancel for test");
        var secondDoc = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("000000001", "000000002"))));
        var id = secondDoc.Transactions.Single().Id;
        var second = await ProcessReviewed(id, (await Review(id)).ReviewFingerprint!);
        Assert.That(second.ResourceId, Is.EqualTo(first.ResourceId)); Assert.That(second.Duplicate, Is.True);
        await using var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connection));
        Assert.That((await db.SalesOrders.SingleAsync(x => x.Id == first.ResourceId)).Status, Is.EqualTo(OrderStatus.Cancelled));
    }

    private sealed class ReviewClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class ReviewActor(string name) : DERP.Abstractions.ICurrentActor { public string ActorId => name; }

    [Test]
    public async Task Reviews_expire_and_are_actor_bound_without_erasing_another_reviewers_approval()
    {
        var setup = await ProcessingSetup();
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var options = services.GetRequiredService<DbContextOptions<EdiDbContext>>();
        var partners = services.GetRequiredService<PartnerOperations>();
        var processors = services.GetServices<IInboundEdiProcessor>();
        var clock = new ReviewClock(DateTimeOffset.UtcNow.AddDays(1));
        var events = services.GetRequiredService<DERP.Abstractions.Events.IEventPublisherFactory>();
        var operations = new EdiProcessingOperations(options, partners, new Actor(), clock, processors, events);
        var review = await operations.Preview(setup.Id);
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), clock, new Actor(), authorizer);
        var other = new EdiProcessingOperations(options, partners, new ReviewActor("another-reviewer"), clock, processors, events);
        var wrongActor = Assert.ThrowsAsync<EdiProcessingException>(() => other.Process(sales, setup.Id, new(review.ReviewFingerprint!, true)));
        Assert.That(wrongActor!.Code, Is.EqualTo("stale-processing-review"));
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ReviewedBy, Is.EqualTo("edi-test"));
        clock.Now = review.ExpiresAt!.Value; // Expiry is exclusive, not one request later.
        var expired = Assert.ThrowsAsync<EdiProcessingException>(() => operations.Process(sales, setup.Id, new(review.ReviewFingerprint!, true)));
        Assert.That(expired!.Code, Is.EqualTo("stale-processing-review"));
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ReviewFingerprint, Is.Null);
    }

    private sealed class BeforeSalesProcessor(IInboundEdiProcessor inner, Func<Task> before) : IInboundEdiProcessor
    {
        public string TransactionSetCode => inner.TransactionSetCode;
        public string ProcessorKey => inner.ProcessorKey;
        public string ProcessorVersion => inner.ProcessorVersion;
        public Task<EdiProcessorPreview> PreviewAsync(EdiTransactionContext context, DbContext transaction, CancellationToken ct) => inner.PreviewAsync(context, transaction, ct);
        public async Task<EdiProcessingResult> ProcessAsync(SalesAccounting sales, EdiTransactionContext context, EdiProcessorPreview preview,
            Func<DbContext, EdiProcessingResult, CancellationToken, Task> complete, CancellationToken ct)
        { await before(); return await inner.ProcessAsync(sales, context, preview, complete, ct); }
    }

    [Test]
    public async Task Last_moment_item_change_is_rechecked_inside_the_sales_transaction()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var processor = new BeforeSalesProcessor(services.GetRequiredService<IInboundEdiProcessor>(), async () =>
        {
            await using var change = provider.CreateAsyncScope();
            var inventory = change.ServiceProvider.GetRequiredService<DERP.Inventory.InventoryDbContext>();
            var item = await inventory.Items.SingleAsync(x => x.Id == review.Data!.Lines.Single().ItemId);
            item.Rename("Changed after claim before Sales"); await inventory.SaveChangesAsync();
        });
        var operations = new EdiProcessingOperations(services.GetRequiredService<DbContextOptions<EdiDbContext>>(),
            services.GetRequiredService<PartnerOperations>(), new Actor(), TimeProvider.System, [processor],
            services.GetRequiredService<DERP.Abstractions.Events.IEventPublisherFactory>());
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer);
        var stale = Assert.ThrowsAsync<EdiProcessingException>(() => operations.Process(sales, setup.Id, new(review.ReviewFingerprint!, true)));
        Assert.That(stale!.Code, Is.EqualTo("stale-processing-review"));
        var detail = await TransactionDetail(setup.Id);
        Assert.That(detail.Transaction.ProcessingStatus, Is.EqualTo("NeedsAttention"));
        Assert.That(detail.Transaction.ResultResourceId, Is.Null);
        Assert.That(detail.Attempts.First().Outcome, Is.EqualTo("Failed"));
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.Zero);
    }

    private sealed class LostCommitReplyProcessor(IInboundEdiProcessor inner) : IInboundEdiProcessor
    {
        public string TransactionSetCode => inner.TransactionSetCode;
        public string ProcessorKey => inner.ProcessorKey;
        public string ProcessorVersion => inner.ProcessorVersion;
        public Task<EdiProcessorPreview> PreviewAsync(EdiTransactionContext context, DbContext transaction, CancellationToken ct) => inner.PreviewAsync(context, transaction, ct);
        public async Task<EdiProcessingResult> ProcessAsync(SalesAccounting sales, EdiTransactionContext context, EdiProcessorPreview preview,
            Func<DbContext, EdiProcessingResult, CancellationToken, Task> complete, CancellationToken ct)
        {
            await inner.ProcessAsync(sales, context, preview, complete, ct);
            throw new IOException("simulated lost commit reply");
        }
    }

    [Test]
    public async Task Committed_result_is_recovered_after_a_lost_reply_without_falsely_recording_failure()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var operations = new EdiProcessingOperations(services.GetRequiredService<DbContextOptions<EdiDbContext>>(),
            services.GetRequiredService<PartnerOperations>(), new Actor(), TimeProvider.System,
            [new LostCommitReplyProcessor(services.GetRequiredService<IInboundEdiProcessor>())],
            services.GetRequiredService<DERP.Abstractions.Events.IEventPublisherFactory>());
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer);
        var result = await operations.Process(sales, setup.Id, new(review.ReviewFingerprint!, true));
        Assert.That(result.ResourceId, Is.Not.EqualTo(Guid.Empty));
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ProcessingStatus, Is.EqualTo("Processed"));
        Assert.That((await TransactionDetail(setup.Id)).Attempts.First().Outcome, Is.EqualTo("Processed"));
        Assert.That(await EventCount(EdiEvents.TransactionFailed, "transactionId", setup.Id), Is.Zero);
        Assert.That(await EventCount(EdiEvents.TransactionProcessed, "transactionId", setup.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Numeric_formatting_is_not_business_change_but_delivery_instructions_are()
    {
        var setup = await ProcessingSetup();
        var firstReview = await Review(setup.Id);
        await ProcessReviewed(setup.Id, firstReview.ReviewFingerprint!);
        var document = X12Codec.Read(setup.Text);
        document.Segments.Single(x => x.Tag == "PO1").Elements[3] = "10.0000";
        document.Segments.Single(x => x.Tag == "BEG").Elements[2] = "NUMERIC-FORMATTING";
        var firstNumeric = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(X12Codec.Write(document))));
        var firstId = firstNumeric.Transactions.Single().Id;
        var firstNumericReview = await Review(firstId);
        await ProcessReviewed(firstId, firstNumericReview.ReviewFingerprint!);
        var formatting = X12Codec.Write(document).Replace("10.0000", "10");
        var secondNumeric = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(formatting)));
        var secondReview = await Review(secondNumeric.Transactions.Single().Id);
        Assert.That(secondReview.Data!.BusinessFingerprint, Is.EqualTo(firstNumericReview.Data!.BusinessFingerprint));
        Assert.That(secondReview.Diagnostics.Select(x => x.Code), Does.Contain("duplicate-business-transaction"));
        document = X12Codec.Read(setup.Text);
        document.Segments.Insert(4, new("N1", ["ST", "NEW DELIVERY INSTRUCTIONS", "92", "0042"]));
        document.Segments.Single(x => x.Tag == "SE").Elements[0] = "6";
        var delivery = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(X12Codec.Write(document))));
        Assert.That((await Review(delivery.Transactions.Single().Id)).Diagnostics.Select(x => x.Code), Does.Contain("business-content-conflict"));
    }

    [Test]
    public async Task Unproven_legacy_reenvelope_is_a_conflict_until_the_exact_original_is_associated()
    {
        var setup = await ProcessingSetup();
        var detail = await TransactionDetail(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<Inbound850Operations>();
        var preview = await imports.Preview(detail.Transaction.PartnerId!.Value, setup.Text);
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer,
            eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        await imports.Create(sales, detail.Transaction.PartnerId.Value, setup.Text, preview.ReviewFingerprint);
        var reenvelope = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("000000001", "000000003"))));
        var otherId = reenvelope.Transactions.Single().Id;
        Assert.That((await Review(otherId)).Diagnostics.Select(x => x.Code), Does.Contain("business-content-conflict"));
        await ProcessReviewed(setup.Id, (await Review(setup.Id)).ReviewFingerprint!);
        Assert.That((await Review(otherId)).Diagnostics.Select(x => x.Code), Does.Contain("duplicate-business-transaction"));
    }

    [Test]
    public async Task Processing_requires_confirmation_and_authorization()
    {
        var setup = await ProcessingSetup();
        var review = await Review(setup.Id);
        await using var scope = provider.CreateAsyncScope();
        await using var source = NpgsqlDataSource.Create(connection);
        var sales = new SalesAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, new Actor(), authorizer);
        var operations = scope.ServiceProvider.GetRequiredService<EdiProcessingOperations>();
        var unconfirmed = Assert.ThrowsAsync<EdiProcessingException>(() => operations.Process(sales, setup.Id, new(review.ReviewFingerprint!, false)));
        Assert.That(unconfirmed!.Code, Is.EqualTo("processing-confirmation-required"));
        authorizer.Allowed = false;
        try
        {
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Preview(setup.Id));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Process(sales, setup.Id, new(review.ReviewFingerprint!, true)));
        }
        finally { authorizer.Allowed = true; }
        Assert.That((await TransactionDetail(setup.Id)).Transaction.ProcessingStatus, Is.EqualTo("ReadyForReview"));
    }
}
