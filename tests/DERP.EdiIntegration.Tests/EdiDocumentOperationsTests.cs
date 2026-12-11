using System.Security.Cryptography;
using System.Text;
using DERP.EDI;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.EdiIntegration.Tests;

public sealed partial class PartnerOperationsTests
{
    private async Task<(Guid PartnerId, string Text)> ReceiptSetup()
    {
        var setup = await InboundSetup();
        var remote = "R" + Guid.NewGuid().ToString("N")[..12];
        var profile = setup.Profile with { Remote = setup.Profile.Remote with { InterchangeId = remote, ApplicationId = remote } };
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PartnerOperations>().SaveCustomer(profile, setup.Version,
            setup.CustomerId, true, scope.ServiceProvider.GetRequiredService<DERP.Customers.CustomersDbContext>());
        var document = X12Codec.Read(setup.Text);
        document.Segments[0].Elements[5] = remote.PadRight(15);
        document.Segments.Single(x => x.Tag == "GS").Elements[1] = remote;
        return (profile.Id, X12Codec.Write(document));
    }

    private async Task<Guid> ReceiveDocument(byte[] payload)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().Receive(payload, "test", "../../original.x12");
    }

    private async Task<EdiDocumentDetail> ReadDocument(Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().Get(id))!;
    }

    [Test]
    public async Task Receipts_retain_exact_original_bytes_and_audited_transaction_inspection()
    {
        var setup = await ReceiptSetup();
        var payload = Encoding.UTF8.GetBytes("\uFEFF\r\n" + setup.Text.Replace("~", "~\r\n"));
        var id = await ReceiveDocument(payload);
        var detail = await ReadDocument(id);
        Assert.Multiple(() =>
        {
            Assert.That(detail.Document.RawPayload, Is.EqualTo(payload));
            Assert.That(detail.Document.ContentHash, Is.EqualTo(Convert.ToHexString(SHA256.HashData(payload))));
            Assert.That(detail.Document.OriginalFilename, Is.EqualTo("../../original.x12"));
            Assert.That(detail.Document.ReceivedBy, Is.EqualTo("edi-test"));
            Assert.That(detail.Document.PartnerId, Is.EqualTo(setup.PartnerId));
            Assert.That(detail.Document.EnvelopeStatus, Is.EqualTo("Valid"));
            Assert.That(detail.Transactions.Single().BusinessReference, Is.EqualTo("CUSTOMER-PO-1"));
            Assert.That(detail.Transactions.Single().ProcessingStatus, Is.EqualTo("Received"));
        });
        await using var scope = provider.CreateAsyncScope();
        var operations = scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>();
        var transaction = (await operations.GetTransaction(detail.Transactions.Single().Id))!;
        Assert.That(transaction.Attempts.Single().ProcessorKey, Is.EqualTo("inbound-inspection"));
        Assert.That(transaction.Attempts.Single().CompletedAt, Is.Not.Null);
        Assert.That((await operations.List()).Select(x => x.Id), Does.Contain(id));
        Assert.That(await operations.List("Outbound"), Is.Empty);
        Assert.That(await operations.Get(Guid.NewGuid()), Is.Null);
        Assert.That(await operations.GetTransaction(Guid.NewGuid()), Is.Null);
        Assert.That(await scope.ServiceProvider.GetRequiredService<DERP.Customers.CustomersDbContext>().Customers.CountAsync(), Is.GreaterThan(0));
    }

    [TestCase("not an interchange")]
    [TestCase("ISA*bad~")]
    public async Task Malformed_receipts_remain_inspectable_without_invented_transaction_identities(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var detail = await ReadDocument(await ReceiveDocument(bytes));
        Assert.That(detail.Document.RawPayload, Is.EqualTo(bytes));
        Assert.That(detail.Document.EnvelopeStatus, Is.EqualTo("Invalid"));
        Assert.That(detail.Document.Diagnostics, Does.Contain("invalid-x12-envelope"));
        Assert.That(detail.Transactions, Is.Empty);
    }

    [Test]
    public async Task Invalid_utf8_is_retained_instead_of_replaced_or_discarded()
    {
        byte[] bytes = [0xff, 0xfe, 0x00];
        var detail = await ReadDocument(await ReceiveDocument(bytes));
        Assert.That(detail.Document.RawPayload, Is.EqualTo(bytes));
        Assert.That(detail.Document.EnvelopeStatus, Is.EqualTo("Invalid"));
    }

    [Test]
    public async Task Identical_retransmissions_are_separate_receipts_with_shared_physical_identity()
    {
        var setup = await ReceiptSetup();
        var bytes = Encoding.UTF8.GetBytes(setup.Text);
        var ids = await Task.WhenAll(ReceiveDocument(bytes), ReceiveDocument(bytes));
        Assert.That(ids[0], Is.Not.EqualTo(ids[1]));
        var first = await ReadDocument(ids[0]);
        var second = await ReadDocument(ids[1]);
        Assert.That(first.IdenticalReceipts, Does.Contain(ids[1]));
        Assert.That(first.Document.ContentHash, Is.EqualTo(second.Document.ContentHash));
        Assert.That(first.Transactions.Single().Id, Is.Not.EqualTo(second.Transactions.Single().Id));
    }

    [Test]
    public async Task Unsupported_transactions_and_multiple_transaction_sets_are_retained()
    {
        var setup = await ReceiptSetup();
        var document = X12Codec.Read(setup.Text);
        var single = document.Segments.Single(x => x.Tag == "ST");
        single.Elements[0] = "810";
        var unsupported = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(X12Codec.Write(document))));
        Assert.That(unsupported.Document.EnvelopeStatus, Is.EqualTo("Valid"));
        Assert.That(unsupported.Transactions.Single().ProcessingStatus, Is.EqualTo("Unsupported"));
        await using var scope = provider.CreateAsyncScope();
        var operations = scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>();
        Assert.That((await operations.GetTransaction(unsupported.Transactions.Single().Id))!.Attempts.Single().Diagnostics,
            Does.Contain("unsupported-transaction-set"));
        document = X12Codec.Read(setup.Text);
        var start = document.Segments.FindIndex(x => x.Tag == "ST");
        var end = document.Segments.FindIndex(x => x.Tag == "SE");
        document.Segments.InsertRange(end + 1, document.Segments.Skip(start).Take(end - start + 1).ToArray());
        document.Segments.Single(x => x.Tag == "GE").Elements[0] = "2";
        var multi = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(X12Codec.Write(document))));
        Assert.That(multi.Transactions.Select(x => x.TransactionOrdinal), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(multi.Transactions.Select(x => x.ProcessingStatus), Is.All.EqualTo("Unsupported"));
    }

    [Test]
    public async Task Unknown_ambiguous_and_mismatched_partners_are_not_guessed()
    {
        var setup = await ReceiptSetup();
        var unknownText = setup.Text.Replace("ZZ*DERP           ", "ZZ*UNKNOWN        ");
        var unknown = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(unknownText)));
        Assert.That(unknown.Document.PartnerId, Is.Null);
        Assert.That(unknown.Document.Diagnostics, Does.Contain("unknown-trading-partner"));
        Assert.That(unknown.Transactions.Single().ProcessingStatus, Is.EqualTo("NeedsAttention"));
        var mismatch = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text.Replace("*0*T*", "*0*P*"))));
        Assert.That(mismatch.Document.PartnerId, Is.EqualTo(setup.PartnerId));
        Assert.That(mismatch.Document.Diagnostics, Does.Contain("trading-partner-agreement-mismatch"));
        await using var scope = provider.CreateAsyncScope();
        var partners = scope.ServiceProvider.GetRequiredService<PartnerOperations>();
        var partner = (await partners.Get(setup.PartnerId))!;
        await partners.Save(partner.Profile() with { Id = Guid.NewGuid(), Code = "AMB-" + Guid.NewGuid().ToString("N")[..8] },
            Guid.Empty, await Vendor(), true);
        var ambiguous = await ReadDocument(await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text)));
        Assert.That(ambiguous.Document.PartnerId, Is.Null);
        Assert.That(ambiguous.Document.Diagnostics, Does.Contain("ambiguous-trading-partner"));
    }

    [Test]
    public async Task Database_and_context_guards_retain_original_evidence_and_completed_attempts()
    {
        var setup = await ReceiptSetup();
        var id = await ReceiveDocument(Encoding.UTF8.GetBytes(setup.Text));
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EdiDbContext>();
        var document = await db.Documents.SingleAsync(x => x.Id == id);
        db.Entry(document).Property(x => x.RawPayload).CurrentValue = [1, 2, 3];
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var transactionId = (await db.Transactions.SingleAsync(x => x.DocumentId == id)).Id;
        var attempt = await db.ProcessingAttempts.SingleAsync(x => x.TransactionId == transactionId);
        db.Entry(attempt).Property(x => x.Outcome).CurrentValue = "Changed";
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Remove(await db.Documents.SingleAsync(x => x.Id == id));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await db.SaveChangesAsync());
        await using var sql = new NpgsqlConnection(connection);
        await sql.OpenAsync();
        async Task Change(string statement)
        {
            await using var command = new NpgsqlCommand(statement, sql);
            command.Parameters.AddWithValue("id", id);
            await command.ExecuteNonQueryAsync();
        }
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.documents SET raw_payload = decode('00', 'hex') WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.documents SET content_hash = repeat('0', 64) WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("DELETE FROM edi.documents WHERE id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.transactions SET transaction_control_number = '9999' WHERE document_id = @id"));
        Assert.ThrowsAsync<PostgresException>(() => Change("UPDATE edi.processing_attempts SET outcome = 'Changed' WHERE transaction_id IN (SELECT id FROM edi.transactions WHERE document_id = @id)"));
        Assert.ThrowsAsync<PostgresException>(() => Change("DELETE FROM edi.processing_attempts WHERE transaction_id IN (SELECT id FROM edi.transactions WHERE document_id = @id)"));
    }

    [Test]
    public async Task Interrupted_receipt_inspection_rolls_back_metadata_and_can_resume_concurrently()
    {
        var setup = await ReceiptSetup();
        var bytes = Encoding.UTF8.GetBytes(setup.Text);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        await using var sql = new NpgsqlConnection(connection);
        await sql.OpenAsync();
        await using (var create = new NpgsqlCommand("""
            CREATE FUNCTION edi.test_interrupt() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'test interruption' USING ERRCODE = '40001'; END $$;
            CREATE TRIGGER test_interrupt BEFORE INSERT ON edi.transactions FOR EACH ROW EXECUTE FUNCTION edi.test_interrupt();
            """, sql)) await create.ExecuteNonQueryAsync();
        try
        {
            var failure = Assert.ThrowsAsync<InvalidOperationException>(() => ReceiveDocument(bytes));
            Assert.That(failure!.InnerException?.InnerException, Is.TypeOf<PostgresException>());
            Assert.That(((PostgresException)failure.InnerException!.InnerException!).SqlState, Is.EqualTo("40001"));
        }
        finally
        {
            await using var drop = new NpgsqlCommand("DROP TRIGGER test_interrupt ON edi.transactions; DROP FUNCTION edi.test_interrupt();", sql);
            await drop.ExecuteNonQueryAsync();
        }
        Guid id;
        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EdiDbContext>();
            var receipt = await db.Documents.AsNoTracking().SingleAsync(x => x.ContentHash == hash);
            id = receipt.Id;
            Assert.That(receipt.EnvelopeStatus, Is.EqualTo("Received"));
            Assert.That(receipt.RawPayload, Is.EqualTo(bytes));
            Assert.That(await db.Transactions.AnyAsync(x => x.DocumentId == id), Is.False);
        }
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().Inspect(id);
        }));
        var detail = await ReadDocument(id);
        Assert.That(detail.Transactions, Has.Count.EqualTo(1));
        Assert.That(detail.Document.EnvelopeStatus, Is.EqualTo("Valid"));
        await using var last = provider.CreateAsyncScope();
        var result = await last.ServiceProvider.GetRequiredService<EdiDocumentOperations>().GetTransaction(detail.Transactions.Single().Id);
        Assert.That(result!.Attempts, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Receipt_identities_and_hash_lookups_are_isolated_to_the_company_database()
    {
        var bytes = Encoding.UTF8.GetBytes("company isolation receipt");
        var firstId = await ReceiveDocument(bytes);
        var otherConnection = new NpgsqlConnectionStringBuilder(connection)
        { Database = "derp_edi_isolation_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        var contexts = ModuleContexts.CreateAll(otherConnection);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            var db = contexts.OfType<EdiDbContext>().Single();
            var partners = new PartnerOperations(db, contexts.OfType<DERP.Vendors.VendorsDbContext>().Single(), authorizer);
            var operations = new EdiDocumentOperations(db, partners, new Actor(), TimeProvider.System, DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
            Assert.That(await operations.Get(firstId), Is.Null);
            Assert.That(await operations.List(), Is.Empty);
            var secondId = await operations.Receive(bytes, "test-other-company", null);
            var second = await operations.Get(secondId);
            Assert.That(second!.IdenticalReceipts, Is.Empty);
            Assert.That(await operations.Get(firstId), Is.Null);
            Assert.That(await ReadDocument(firstId), Is.Not.Null);
            await using var firstScope = provider.CreateAsyncScope();
            Assert.That(await firstScope.ServiceProvider.GetRequiredService<EdiDocumentOperations>().Get(secondId), Is.Null);
        }
        finally
        {
            await contexts.OfType<EdiDbContext>().Single().Database.EnsureDeletedAsync();
            foreach (var context in contexts) await context.DisposeAsync();
        }
    }

    [Test]
    public async Task Receipt_operations_enforce_authorization_before_reading_or_writing()
    {
        authorizer.Allowed = false;
        try
        {
            await using var scope = provider.CreateAsyncScope();
            var operations = scope.ServiceProvider.GetRequiredService<EdiDocumentOperations>();
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Receive([1], "test", null));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.List());
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Get(Guid.NewGuid()));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.GetTransaction(Guid.NewGuid()));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Inspect(Guid.NewGuid()));
        }
        finally { authorizer.Allowed = true; }
    }
}
