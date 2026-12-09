using System.Globalization;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using DERP.GL;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.ProcureToPay;

public sealed record PurchasingAccounts(Guid Inventory, Guid ReceivedNotInvoiced, Guid Payables, Guid Cash,
    Guid FreightExpense = default, Guid PurchaseTaxExpense = default, Guid LedgerId = default);
public sealed record ReceivingSelection(Guid OrderLineId, Guid BinId, decimal Quantity);

/// <summary>Single-company/currency, receipt-accrual purchase-to-pay integration. No price variances or valued issues.</summary>
public sealed partial class PurchasingAccounting(NpgsqlDataSource dataSource, PurchasingAccounts accounts,
    TimeProvider timeProvider, ICurrentActor currentActor, IOperationAuthorizer authorizer, DERP.Abstractions.Events.IEventPublisherFactory? eventPublishers = null)
{
    private string Actor() => !string.IsNullOrWhiteSpace(currentActor.ActorId) && currentActor.ActorId.Length <= 200
        ? currentActor.ActorId : throw new InvalidOperationException("A valid actor is required.");
    private async Task Require(string verb, Guid resource, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(verb, resource, ct)) throw new UnauthorizedAccessException("Purchasing operation denied.");
    }
    private static string Request(object value) => JsonSerializer.Serialize(value);
    private static string Decimal(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    private static bool QuantityValid(decimal q) => q > 0 && q <= 999999999999999.9999m && decimal.Round(q,4) == q;
    private static bool MoneyValid(decimal q) => q > 0 && q <= 99999999999999999.99m && decimal.Round(q,2) == q;
    private static void CommandId(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("A stable caller command UUID is required.");
    }
    private async Task<bool> AccountsValid(PurchasingSession s, CancellationToken ct, bool inspection = false)
    {
        var ids = new[] { accounts.Inventory, accounts.ReceivedNotInvoiced, accounts.Payables, accounts.Cash };
        if (ids.Distinct().Count() != 4 || ids.Contains(Guid.Empty)) return false;
        // Receiving is READ COMMITTED: stabilize account eligibility through commit as well.
        var rows = inspection
            ? await s.Gl.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct)
            : await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = ANY({ids}) ORDER BY id FOR SHARE").ToListAsync(ct);
        return rows.Count == 4 && rows.All(a => a.IsActive && a.Type == (a.Id == accounts.Inventory || a.Id == accounts.Cash ? AccountType.Asset : AccountType.Liability));
    }
    private async Task<T> Run<T>(Func<PurchasingSession, Task<T>> action, CancellationToken ct, bool receiving = false)
    {
        var audit = new AuditingSaveChangesInterceptor(timeProvider, currentActor);
        for (var attempt = 0; ; attempt++)
        {
            await using var s = await PurchasingSession.Open(dataSource, audit, ct, receiving);
            try { var result = await action(s); await s.Commit(ct); return result; }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { /* rollback and retry the whole command with fresh contexts */ }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" } || e is DbUpdateConcurrencyException) return true;
        return false;
    }
    private async Task<PurchaseOperation?> PreviousPurchase(PurchasingSession s, Guid id, Guid orderId, string verb, string request, CancellationToken ct)
    {
        CommandId(id);
        var previous = await s.Purchasing.Operations.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (previous is not null && (previous.PurchaseOrderId != orderId || previous.Operation != verb || previous.Request != request || previous.Actor != Actor()))
            throw new InvalidOperationException("Command UUID belongs to another request or actor.");
        return previous;
    }
    private async Task<PayablesOperation?> PreviousPayables(PurchasingSession s, Guid id, Guid resource, string verb, string request, CancellationToken ct)
    {
        CommandId(id);
        var previous = await s.Payables.Operations.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (previous is not null && (previous.ResourceId != resource || previous.Operation != verb || previous.Request != request || previous.Actor != Actor()))
            throw new InvalidOperationException("Command UUID belongs to another request or actor.");
        return previous;
    }
    private async Task<PurchaseOperation> RecordPurchase(PurchasingSession s, Guid id, PurchaseOrder order, string verb,
        string request, PurchaseOrderStatus before, DecisionEvaluation evaluation, object evidence, CancellationToken ct)
    {
        // Advance the aggregate token for every downstream operation, including quantity reservations.
        order.Version = Guid.NewGuid();
        await s.Purchasing.SaveChangesAsync(ct);
        var funding = await (from f in s.Payables.OrderFunding.AsNoTracking()
            join p in s.Payables.Payments.AsNoTracking() on f.PaymentId equals p.Id
            where f.OrderId == order.Id
            select new { f.Id, f.PaymentId, f.Method, p.Amount, p.AccountingDate }).ToListAsync(ct);
        var record = new PurchaseOperation(id, order.Id, verb, request, Actor(), timeProvider.GetUtcNow(), before, order.Status,
            evaluation, order.Version, Request(new { Order = new { order.Id, order.Number, order.VendorId, order.OrderDate, order.Status,
                Lines = order.Lines.Select(l => new { l.Id, l.ItemId, l.Quantity, l.UnitCost, l.VendorItemNumber }).ToArray() }, Funding = funding, Evidence = evidence }));
        s.Purchasing.Add(record); await s.Purchasing.SaveChangesAsync(ct); return record;
    }
    private async Task RecordPayables(PurchasingSession s, Guid id, Guid resource, string verb, string request,
        DecisionEvaluation evaluation, object evidence, CancellationToken ct)
    {
        s.Payables.Add(new PayablesOperation(id, resource, verb, request, Actor(), timeProvider.GetUtcNow(), evaluation, Request(evidence)));
        await s.Payables.SaveChangesAsync(ct);
    }
    private async Task<JournalEntry> Journal(PurchasingSession s, string source, Guid documentId, DateOnly date,
        string description, decimal amount, Guid debit, Guid credit, CancellationToken ct, DateOnly? occurrenceDate = null)
    {
        var j = new JournalEntry(date, description, source, documentId.ToString(), accounts.LedgerId, occurrenceDate: occurrenceDate ?? date);
        j.AddPosting(debit, amount, 0); j.AddPosting(credit, 0, amount);
        return await new GlPosting(authorizer, currentActor, timeProvider, eventPublishers).PostInTransaction(s.Gl, j, ct);
    }
    private OperationPreview Preview(Guid id, Guid version, string verb, DecisionEvaluation evaluation) =>
        new(id, version, timeProvider.GetUtcNow(), verb, evaluation);

    private static DecisionEvaluation Denied(string verb) => OperationGraph(verb).Evaluate(_ => false);

    private async Task<DecisionEvaluation?> PreviewPermission(string readVerb, string verb, Guid id, CancellationToken ct)
    {
        await Require(readVerb, id, ct);
        return await authorizer.IsAllowed(verb, id, ct) ? null : Denied(verb);
    }

    private static async Task<PurchaseOrder> InspectOrder(PurchasingSession s, Guid id, CancellationToken ct) =>
        await s.Purchasing.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new KeyNotFoundException("Purchase order was not found.");

    private static async Task<PurchaseOrder> Order(PurchasingSession s, Guid id, CancellationToken ct) =>
        await s.Purchasing.PurchaseOrders.FromSqlInterpolated($"SELECT * FROM purchasing.purchase_orders WHERE id = {id} FOR UPDATE")
            .Include(o => o.Lines).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Purchase order was not found.");
}
