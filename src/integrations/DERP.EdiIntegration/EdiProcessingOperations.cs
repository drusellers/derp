using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.OrderToCash;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.EdiIntegration;

/// <summary>User-driven, company-local processing. The outer transaction only holds the business advisory gate.
/// New-order state/history/publication enlist in Sales' existing transaction; no distributed commit is involved.</summary>
public sealed class EdiProcessingOperations(DbContextOptions<EdiDbContext> options, PartnerOperations authorization, ICurrentActor actor,
    TimeProvider clock, IEnumerable<IInboundEdiProcessor> processors, IEventPublisherFactory events)
{
    private readonly IReadOnlyDictionary<string, IInboundEdiProcessor> registry = processors.ToDictionary(x => x.TransactionSetCode, StringComparer.Ordinal);

    private EdiDbContext Open() => new(options);

    private async Task<EdiTransactionContext> Source(EdiDbContext db, Guid id, bool locked, CancellationToken ct)
    {
        await authorization.Require("ReadEdiTransaction", id, ct);
        var row = locked
            ? await db.Transactions.FromSqlInterpolated($"SELECT * FROM edi.transactions WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct)
            : await db.Transactions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null) throw new KeyNotFoundException("EDI transaction not found.");
        await authorization.Require("ReadEdiDocument", row.DocumentId, ct);
        var document = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == row.DocumentId, ct);
        return new(document, row);
    }

    private async Task Gate(EdiDbContext db, Guid id, CancellationToken ct)
    {
        var source = await Source(db, id, false, ct);
        var row = source.Transaction;
        var key = row.PartnerId is { } partner && row.BusinessReference is { } reference
            ? "edi-business:" + Inbound850Operations.CommandId(partner, reference)
            : "edi-transaction:" + id;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    private IInboundEdiProcessor Processor(EdiTransactionContext source)
    {
        if (source.Document.Direction != "Inbound" || source.Document.EnvelopeStatus != "Valid")
            throw new EdiProcessingException("invalid-x12-envelope", "Only retained valid inbound interchanges can be processed.");
        if (!registry.TryGetValue(source.Transaction.TransactionSetCode, out var processor))
            throw new EdiProcessingException("unsupported-transaction-set", "No inbound processor is registered for this transaction set.");
        return processor;
    }

    private static string Token(EdiTransactionContext source, IInboundEdiProcessor processor, EdiProcessorPreview data) =>
        Inbound850Operations.Hash(JsonSerializer.Serialize(new
        {
            source.Transaction.Id, DocumentId = source.Document.Id, source.Document.ContentHash, source.Transaction.PartnerId,
            processor.ProcessorKey, processor.ProcessorVersion, data.ReviewFingerprint, data.BusinessFingerprint
        }));

    public async Task ResolvePartner(Guid id, Guid partnerId, bool confirmed, CancellationToken ct = default)
    {
        await authorization.Require("ResolveEdiTransaction", id, ct);
        if (!confirmed) throw new EdiProcessingException("processing-confirmation-required", "Explicitly confirm the selected trading partner.");
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await Gate(db, id, ct);
        var source = await Source(db, id, true, ct);
        if (source.Transaction.PartnerId is { } existing)
        {
            if (existing != partnerId) throw new DbUpdateConcurrencyException("The transaction already has a resolved partner. It cannot be reassigned.");
            return;
        }
        if (source.Document.Direction != "Inbound" || source.Document.EnvelopeStatus != "Valid"
            || source.Transaction.ProcessingStatus is EdiProcessingStatus.Processing or EdiProcessingStatus.Processed)
            throw new EdiProcessingException("invalid-partner-resolution", "Only an unresolved, valid inbound transaction can receive an explicit partner resolution.");
        await authorization.Require("ReadEdiPartner", partnerId, ct);
        await authorization.Require("ImportEdiSalesOrder", partnerId, ct);
        var partner = await db.Partners.FromSqlInterpolated($"SELECT * FROM edi.partners WHERE id = {partnerId} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Trading partner not found.");
        if (!partner.IsActive || partner.CustomerId is not { } customerId)
            throw new EdiProcessingException("inactive-or-unlinked-trading-partner", "Select an active customer-linked partner.");
        await authorization.Require("ReadCustomer", customerId, ct);
        try { partner.Profile().Validate(DERP.EDI.X12Codec.Read(System.Text.Encoding.UTF8.GetString(source.Document.RawPayload)), DERP.EDI.EdiDirection.Inbound); }
        catch (DERP.EDI.X12Exception ex) { throw new EdiProcessingException("trading-partner-agreement-mismatch", ex.Message); }
        source.Transaction.PartnerId = partnerId; source.Transaction.BusinessFingerprint = null;
        source.Transaction.ProcessingStatus = EdiProcessingStatus.Received; ClearReview(source.Transaction);
        var attempt = await Attempt(db, source.Transaction, "partner-resolution", "1", ct);
        attempt.CompletedAt = clock.GetUtcNow(); attempt.Outcome = "Resolved";
        attempt.Diagnostics = JsonSerializer.Serialize(new { Diagnostics = new[] { new EdiDiagnostic("trading-partner-resolved", "Partner selected explicitly; a fresh business review is required.") }, PartnerId = partnerId });
        db.Add(attempt); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }

    public async Task<EdiProcessingPreview> Preview(Guid id, CancellationToken ct = default)
    {
        await authorization.Require("PreviewEdiTransaction", id, ct);
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await Gate(db, id, ct);
        var source = await Source(db, id, true, ct);
        var row = source.Transaction;
        if (row.ProcessingStatus == EdiProcessingStatus.Processed)
        {
            await authorization.Require("ReadOrder", row.ResultResourceId!.Value, ct);
            return new(id, row.DocumentId, null, null, null,
                [new("duplicate-business-transaction", "Already processed. The existing order will not be recreated or overwritten.")], row.ResultResourceId);
        }
        await RecoverAbandoned(db, source, ct);
        EdiProcessorPreview? data = null;
        string? review = null;
        DateTimeOffset? expires = null;
        Guid? existing = null;
        List<EdiDiagnostic> diagnostics = [];
        IInboundEdiProcessor? processor = null;
        try
        {
            processor = Processor(source);
            await CheckSourceConflict(db, source, ct);
            data = await processor.PreviewAsync(source, db, ct);
            existing = await ExistingOrder(db, source, data, ct);
            row.BusinessReference = data.BusinessReference;
            row.BusinessFingerprint = data.BusinessFingerprint;
            row.ProcessingStatus = EdiProcessingStatus.ReadyForReview;
            review = Token(source, processor, data);
            expires = clock.GetUtcNow().AddMinutes(30);
            row.ReviewFingerprint = review; row.ReviewExpiresAt = expires; row.ReviewedBy = actor.ActorId;
            if (existing is not null)
                diagnostics.Add(new("duplicate-business-transaction", "Unchanged business PO: confirmation will associate the existing order, never recreate or overwrite it."));
        }
        catch (EdiProcessingException ex)
        {
            diagnostics.Add(new(ex.Code, ex.Message, ex.Reference));
            existing = ex.RelatedResourceId;
            row.ProcessingStatus = ex.Code.StartsWith("unsupported-", StringComparison.Ordinal)
                ? EdiProcessingStatus.Unsupported : EdiProcessingStatus.NeedsAttention;
            ClearReview(row);
        }
        catch (ArgumentException)
        {
            diagnostics.Add(new("invalid-business-data", "The interpreted order does not satisfy the supported Sales import rules."));
            row.ProcessingStatus = EdiProcessingStatus.NeedsAttention;
            ClearReview(row);
        }
        var attempt = await Attempt(db, row, processor?.ProcessorKey ?? "inbound-preview", processor?.ProcessorVersion ?? "1", ct);
        attempt.CompletedAt = clock.GetUtcNow(); attempt.Outcome = row.ProcessingStatus;
        attempt.Diagnostics = JsonSerializer.Serialize(new { Diagnostics = diagnostics, Review = data, ReviewFingerprint = review, ExpiresAt = expires });
        db.ProcessingAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(id, row.DocumentId, data, review, expires, diagnostics, existing);
    }

    public Task<EdiProcessingResult> Retry(SalesAccounting sales, Guid id, EdiProcessingApproval approval, CancellationToken ct = default) =>
        Process(sales, id, approval, ct);

    public async Task<EdiProcessingResult> Process(SalesAccounting sales, Guid id, EdiProcessingApproval approval, CancellationToken ct = default)
    {
        await authorization.Require("ProcessEdiTransaction", id, ct);
        if (!approval.Confirmed || string.IsNullOrWhiteSpace(approval.ReviewFingerprint))
            throw new EdiProcessingException("processing-confirmation-required", "Generate a preview and explicitly confirm its review fingerprint.");
        Guid? attemptId = null;
        try { return await Execute(sales, id, approval, value => attemptId = value, ct); }
        catch (Exception error) when (attemptId is not null)
        {
            // Cancellation or an uncertain commit must not erase the already committed Started evidence.
            // If completion actually committed, return that result rather than falsely marking it failed.
            using var historyTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15), clock);
            EdiProcessingResult? recovered;
            try { recovered = await Fail(id, attemptId.Value, error, historyTimeout.Token); }
            catch
            {
                Serilog.Log.Error("EDI outcome could not be finalized for transaction {TransactionId}, retained attempt {AttemptId}; explicit recovery is required", id, attemptId.Value);
                throw new EdiProcessingException("processing-outcome-unknown", "The retained attempt could not be finalized. Inspect the transaction after database recovery before retrying.");
            }
            if (recovered is not null)
            {
                await authorization.Require("ReadOrder", recovered.ResourceId, historyTimeout.Token);
                return recovered;
            }
            if (error is UnauthorizedAccessException or OperationCanceledException) throw;
            if (error is EdiProcessingException) throw;
            throw Problem(error);
        }
    }

    private async Task<EdiProcessingResult> Execute(SalesAccounting sales, Guid id, EdiProcessingApproval approval,
        Action<Guid> claimed, CancellationToken ct)
    {
        await using var gate = Open();
        await using var gateTransaction = await gate.Database.BeginTransactionAsync(ct);
        await Gate(gate, id, ct);
        var source = await Source(gate, id, false, ct);
        if (source.Transaction.ProcessingStatus == EdiProcessingStatus.Processed)
        {
            await authorization.Require("ReadOrder", source.Transaction.ResultResourceId!.Value, ct);
            return new(source.Transaction.ResultResourceType!, source.Transaction.ResultResourceId.Value, true);
        }
        var processor = Processor(source);
        var claim = await Claim(id, approval, processor, ct);
        claimed(claim.AttemptId);
        var existing = await ExistingOrder(gate, source, claim.Preview, ct);
        if (existing is { } orderId)
        {
            // No Sales mutation for duplicates, including edited/cancelled orders and legacy receipts.
            var fresh = await processor.PreviewAsync(source, gate, ct);
            if (Token(source, processor, fresh) != approval.ReviewFingerprint)
                throw new EdiProcessingException("stale-processing-review", "Reviewed business inputs changed. Generate a fresh preview.");
            var result = new EdiProcessingResult("sales.orders", orderId, true);
            await Complete(gate, id, claim.AttemptId, approval, fresh, result, ct);
            await gateTransaction.CommitAsync(ct);
            return result;
        }
        // This transaction only holds the advisory gate. All actual new-order effects commit through Sales.
        return await processor.ProcessAsync(sales, source, claim.Preview, async (database, result, token) =>
        {
            await using var enlisted = new EdiDbContext(new DbContextOptionsBuilder<EdiDbContext>()
                .UseNpgsql(database.Database.GetDbConnection(), pg => pg.UseParadeDb()).Options);
            await enlisted.Database.UseTransactionAsync(database.Database.CurrentTransaction!.GetDbTransaction(), token);
            await Complete(enlisted, id, claim.AttemptId, approval, claim.Preview, result, token);
        }, ct);
    }

    private async Task<(Guid AttemptId, EdiProcessorPreview Preview)> Claim(Guid id, EdiProcessingApproval approval,
        IInboundEdiProcessor processor, CancellationToken ct)
    {
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var source = await Source(db, id, true, ct);
        if (await RecoverAbandoned(db, source, ct))
        {
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            throw new EdiProcessingException("stale-processing-review", "An interrupted attempt was recovered. Generate a fresh preview before retrying.");
        }
        var row = source.Transaction;
        EdiProcessorPreview? data = null;
        EdiProcessingException? invalid = null;
        try
        {
            RequireReview(row, approval);
            data = await processor.PreviewAsync(source, db, ct);
            if (Token(source, processor, data) != approval.ReviewFingerprint)
                throw new EdiProcessingException("stale-processing-review", "Reviewed setup or item resolution changed. Generate a fresh preview.");
        }
        catch (EdiProcessingException ex) { invalid = ex; }
        if (invalid is not null)
        {
            // A stale command must not erase somebody else's newer review.
            if (row.ReviewFingerprint == approval.ReviewFingerprint && row.ReviewedBy == actor.ActorId)
            {
                row.ProcessingStatus = EdiProcessingStatus.NeedsAttention;
                ClearReview(row);
            }
            var rejected = await Attempt(db, row, processor.ProcessorKey, processor.ProcessorVersion, ct);
            rejected.Outcome = "ReviewRejected"; rejected.CompletedAt = clock.GetUtcNow();
            rejected.Diagnostics = JsonSerializer.Serialize(new[] { new EdiDiagnostic(invalid.Code, invalid.Message, invalid.Reference) });
            db.Add(rejected); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            throw invalid;
        }
        var attempt = await Attempt(db, row, processor.ProcessorKey, processor.ProcessorVersion, ct);
        row.ProcessingStatus = EdiProcessingStatus.Processing;
        db.Add(attempt); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return (attempt.Id, data!);
    }

    private void RequireReview(EdiTransaction row, EdiProcessingApproval approval)
    {
        if (row.ProcessingStatus is not (EdiProcessingStatus.ReadyForReview or EdiProcessingStatus.Processing)
            || row.ReviewFingerprint != approval.ReviewFingerprint || row.ReviewExpiresAt is null || row.ReviewExpiresAt <= clock.GetUtcNow()
            || row.ReviewedBy != actor.ActorId)
            throw new EdiProcessingException("stale-processing-review", "The review is missing, expired, changed or belongs to another reviewer. Generate a fresh preview.");
    }

    private async Task Complete(EdiDbContext db, Guid id, Guid attemptId, EdiProcessingApproval approval,
        EdiProcessorPreview preview, EdiProcessingResult result, CancellationToken ct)
    {
        await authorization.Require("ProcessEdiTransaction", id, ct);
        await authorization.Require("ReadOrder", result.ResourceId, ct);
        var source = await Source(db, id, true, ct);
        RequireReview(source.Transaction, approval);
        var attempt = await db.ProcessingAttempts.SingleAsync(x => x.Id == attemptId && x.TransactionId == id, ct);
        if (source.Transaction.ProcessingStatus != EdiProcessingStatus.Processing || attempt.CompletedAt is not null || attempt.Actor != actor.ActorId)
            throw new EdiProcessingException("processing-attempt-superseded", "This processing attempt is no longer active. Inspect its retained history.");
        var row = source.Transaction;
        row.BusinessReference = preview.BusinessReference; row.BusinessFingerprint = preview.BusinessFingerprint;
        row.ProcessingStatus = EdiProcessingStatus.Processed; row.ProcessedAt = clock.GetUtcNow();
        row.ResultResourceType = result.ResourceType; row.ResultResourceId = result.ResourceId;
        ClearReview(row);
        attempt.CompletedAt = row.ProcessedAt; attempt.Outcome = result.Duplicate ? "Associated" : "Processed";
        attempt.Diagnostics = JsonSerializer.Serialize(new { Diagnostics = Array.Empty<EdiDiagnostic>(), Review = preview, Approval = approval.ReviewFingerprint, Result = result });
        await db.SaveChangesAsync(ct);
        await events.ForModule<DERP.ModuleDeclarations.EdiIntegrationModule>().Publish(db.Database.CurrentTransaction!.GetDbTransaction(),
            EdiEvents.TransactionProcessed, new EventPublication<EdiTransactionProcessed>(attempt.Id,
                new(id, row.DocumentId, row.PartnerId!.Value, preview.BusinessReference, result.ResourceType, result.ResourceId, result.Duplicate),
                row.ProcessedAt.Value, Entities: [new("edi.transaction", id), new("edi.document", row.DocumentId), new("oms.sales.order", result.ResourceId)]), ct);
    }

    private async Task CheckSourceConflict(EdiDbContext db, EdiTransactionContext source, CancellationToken ct)
    {
        var row = source.Transaction;
        if (row.TransactionSetCode != "850" || row.PartnerId is null || row.BusinessReference is null) return;
        var previous = await db.Transactions.AsNoTracking().Where(x => x.PartnerId == row.PartnerId && x.BusinessReference == row.BusinessReference
            && x.ProcessingStatus == EdiProcessingStatus.Processed).OrderBy(x => x.ProcessedAt).FirstOrDefaultAsync(ct);
        if (previous is null) return;
        await authorization.Require("ReadOrder", previous.ResultResourceId!.Value, ct);
        await authorization.Require("ReadEdiDocument", previous.DocumentId, ct);
        var original = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == previous.DocumentId, ct);
        string oldBody, newBody;
        try
        {
            oldBody = Inbound850Processor.BusinessBody(System.Text.Encoding.UTF8.GetString(original.RawPayload)).GetRawText();
            newBody = Inbound850Processor.BusinessBody(System.Text.Encoding.UTF8.GetString(source.Document.RawPayload)).GetRawText();
        }
        catch (DERP.EDI.X12Exception ex) { throw new EdiProcessingException("unsupported-850-content", ex.Message); }
        if (oldBody != newBody)
            throw new EdiProcessingException("business-content-conflict", "This partner/PO has already been processed with different source business instructions. Resolve the conflict; no existing order is changed.", previous.ResultResourceId);
    }

    private async Task<Guid?> ExistingOrder(EdiDbContext db, EdiTransactionContext source, EdiProcessorPreview preview, CancellationToken ct)
    {
        var partner = source.Transaction.PartnerId!.Value;
        var processed = await db.Transactions.AsNoTracking().Where(x => x.PartnerId == partner
            && x.BusinessReference == preview.BusinessReference && x.ProcessingStatus == EdiProcessingStatus.Processed)
            .OrderBy(x => x.ProcessedAt).FirstOrDefaultAsync(ct);
        if (processed is not null)
        {
            await authorization.Require("ReadOrder", processed.ResultResourceId!.Value, ct);
            if (processed.BusinessFingerprint != preview.BusinessFingerprint)
                throw new EdiProcessingException("business-content-conflict", "This partner/PO already created an order with different business instructions or resolved lines. It will not be overwritten.", processed.ResultResourceId);
            return processed.ResultResourceId;
        }
        var commandId = Inbound850Operations.CommandId(partner, preview.BusinessReference);
        await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>()
            .UseNpgsql(db.Database.GetDbConnection(), pg => pg.UseParadeDb()).Options);
        await sales.Database.UseTransactionAsync(db.Database.CurrentTransaction!.GetDbTransaction(), ct);
        var receipt = await sales.Operations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == commandId, ct);
        var order = await sales.SalesOrders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == commandId, ct);
        if (receipt is null && order is null) return null;
        await authorization.Require("ReadOrder", commandId, ct);
        string Request(string fingerprint) => preview.Addresses is null
            ? JsonSerializer.Serialize(new { customerId = preview.CustomerId, date = preview.Date, purchaseOrderNumber = preview.BusinessReference,
                sourceFingerprint = fingerprint, lines = preview.Lines })
            : JsonSerializer.Serialize(new { customerId = preview.CustomerId, date = preview.Date, purchaseOrderNumber = preview.BusinessReference,
                sourceFingerprint = fingerprint, lines = preview.Lines, addresses = preview.Addresses.ToImport() });
        if (receipt?.Operation != "CreateOrder" || receipt.SalesOrderId != commandId || order is null
            || order.CustomerId != preview.CustomerId || order.CustomerPurchaseOrderNumber != preview.BusinessReference
            || (receipt.Request != Request(preview.SourceFingerprint) && receipt.Request != Request("edi-business-v1:" + preview.BusinessFingerprint)))
            throw new EdiProcessingException("business-content-conflict", "An existing Sales receipt cannot prove these business instructions are unchanged. Retain and review the original source; no order will be recreated or overwritten.", order?.Id);
        // Exact legacy canonical source + original resolved request proves compatibility without rewriting its receipt.
        return commandId;
    }

    private async Task<EdiProcessingAttempt> Attempt(EdiDbContext db, EdiTransaction row, string processor, string version, CancellationToken ct)
    {
        var number = (await db.ProcessingAttempts.Where(x => x.TransactionId == row.Id).MaxAsync(x => (int?)x.AttemptNumber, ct) ?? 0) + 1;
        return new() { TransactionId = row.Id, AttemptNumber = number, StartedAt = clock.GetUtcNow(), Actor = actor.ActorId,
            ProcessorKey = processor, ProcessorVersion = version };
    }

    private static void ClearReview(EdiTransaction row)
    { row.ReviewFingerprint = null; row.ReviewExpiresAt = null; row.ReviewedBy = null; }

    private async Task<bool> RecoverAbandoned(EdiDbContext db, EdiTransactionContext source, CancellationToken ct)
    {
        // Caller owns the business gate. Any Started attempt here has lost its owning invocation.
        // Completion also locks/fences this row, so a lost-gate invocation cannot commit after takeover.
        var attempt = await db.ProcessingAttempts.SingleOrDefaultAsync(x => x.TransactionId == source.Transaction.Id && x.CompletedAt == null, ct);
        if (attempt is null) return false;
        attempt.CompletedAt = clock.GetUtcNow(); attempt.Outcome = "Interrupted";
        attempt.Diagnostics = JsonSerializer.Serialize(new[] { new EdiDiagnostic("processing-interrupted", "The previous invocation ended without a committed outcome. Recovered under the exclusive business gate.") });
        source.Transaction.ProcessingStatus = EdiProcessingStatus.Failed; ClearReview(source.Transaction);
        await PublishFailure(db, source, attempt, "processing-interrupted", ct);
        return true;
    }

    private async Task<EdiProcessingResult?> Fail(Guid id, Guid attemptId, Exception error, CancellationToken ct)
    {
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await db.Transactions.FromSqlInterpolated($"SELECT * FROM edi.transactions WHERE id = {id} FOR UPDATE").SingleAsync(ct);
        if (row.ProcessingStatus == EdiProcessingStatus.Processed)
            return new(row.ResultResourceType!, row.ResultResourceId!.Value, true);
        var attempt = await db.ProcessingAttempts.SingleAsync(x => x.Id == attemptId, ct);
        if (attempt.CompletedAt is not null) return null; // Never mutate completed or superseded evidence.
        var problem = Problem(error);
        attempt.CompletedAt = clock.GetUtcNow(); attempt.Outcome = "Failed";
        attempt.Diagnostics = JsonSerializer.Serialize(new[] { new EdiDiagnostic(problem.Code, problem.Message, problem.Reference) });
        row.ProcessingStatus = problem.Code is "transient-processing-failure" or "processing-interrupted" or "processing-failed"
            ? EdiProcessingStatus.Failed : EdiProcessingStatus.NeedsAttention;
        ClearReview(row);
        await db.SaveChangesAsync(ct);
        var document = await db.Documents.AsNoTracking().SingleAsync(x => x.Id == row.DocumentId, ct);
        await PublishFailure(db, new(document, row), attempt, problem.Code, ct);
        await transaction.CommitAsync(ct);
        return null;
    }

    private Task PublishFailure(EdiDbContext db, EdiTransactionContext source, EdiProcessingAttempt attempt, string code, CancellationToken ct) =>
        events.ForModule<DERP.ModuleDeclarations.EdiIntegrationModule>().Publish(db.Database.CurrentTransaction!.GetDbTransaction(),
            EdiEvents.TransactionFailed, new EventPublication<EdiTransactionFailed>(attempt.Id,
                new(source.Transaction.Id, source.Document.Id, attempt.Id, code), attempt.CompletedAt!.Value,
                Entities: [new("edi.transaction", source.Transaction.Id), new("edi.document", source.Document.Id)]), ct);

    private static EdiProcessingException Problem(Exception error)
    {
        if (error is EdiProcessingException known) return known;
        if (error is OperationCanceledException) return new("processing-interrupted", "Processing was interrupted. Inspect the retained history and generate a fresh preview before retrying.");
        if (error is UnauthorizedAccessException) return new("unauthorized-processing", "Processing authorization was denied. No new order was committed by this attempt.");
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException { SqlState: "23505" })
                return new("sales-operation-conflict", "An existing durable identity conflicts with this import. Inspect the retained source and existing order.");
            if (cause is PostgresException { SqlState: "23503" or "23514" })
                return new("invalid-business-data", "A durable business invariant rejected the import. No new order was committed by this attempt.");
            if (cause is NpgsqlException { IsTransient: true } || cause is DbUpdateConcurrencyException)
                return new("transient-processing-failure", "The database operation failed transiently. Generate a fresh preview and explicitly retry after recovery.");
        }
        if (error is OperationBlockedException)
            return new("sales-business-validation-failed", "Sales business validation blocked the draft. Inspect its source and configuration before retrying.");
        if (error is InvalidOperationException) return new("sales-operation-conflict", "Sales rejected the import or its command receipt. Inspect the existing order and source; it will not be overwritten.");
        if (error is ArgumentException) return new("invalid-business-data", "Sales rejected the supported business values. No new order was committed by this attempt.");
        return new("processing-failed", "Processing failed. Inspect the retained history; no automatic retry is scheduled.");
    }
}
