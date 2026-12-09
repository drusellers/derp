using System.Data;
using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL;
public sealed record RebuildLedgerBalances(Guid CommandId, Guid LedgerId, string Reason);
public sealed record BalanceReconciliation(Guid LedgerId, long MismatchedGrains, long CachedGrains)
{ public bool Matches => MismatchedGrains == 0; }
public sealed class BalanceOperations(NpgsqlDataSource source, IOperationAuthorizer authorizer, ICurrentActor actor, TimeProvider clock)
{
    internal const string Direct = """
        SELECT j.ledger_id, period.fiscal_period_id, p.account_id, p.dimension_set_id, sum(p.debit) debit, sum(p.credit) credit
        FROM gl.postings p JOIN gl.journal_entries j ON j.id=p.journal_entry_id
        JOIN gl.accounting_periods period ON period.ledger_id=j.ledger_id AND period.year=extract(year FROM j.accounting_date) AND period.month=extract(month FROM j.accounting_date)
        WHERE j.status='Posted' AND j.ledger_id=@ledger GROUP BY j.ledger_id,period.fiscal_period_id,p.account_id,p.dimension_set_id
        """;
    public Task<BalanceReconciliation> Reconcile(Guid ledgerId, CancellationToken ct = default) => Run(ledgerId, false, null, ct);
    public Task<BalanceReconciliation> Rebuild(RebuildLedgerBalances request, CancellationToken ct = default)
    {
        if (request.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500 || request.Reason.Any(char.IsControl))
            throw new ArgumentException("Stable command identity and a single-line reason of 1–500 characters are required.");
        return Run(request.LedgerId, true, request, ct);
    }
    private async Task<BalanceReconciliation> Run(Guid ledgerId, bool rebuild, RebuildLedgerBalances? request, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(rebuild ? "RebuildLedgerBalances" : "ReadFinancialReports", ledgerId, ct)) throw new UnauthorizedAccessException("Balance access denied.");
        for (var attempt=0; ;attempt++)
        {
            await using var c = await source.OpenConnectionAsync(ct);
            await using var tx = await c.BeginTransactionAsync(rebuild ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, ct);
            await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(c).Options);
            await db.Database.UseTransactionAsync(tx, ct);
            try
            {
                var ledger = await FinancialContextResolver.Ledger(db, ledgerId == Guid.Empty ? null : ledgerId, ct);
                if (!await authorizer.IsAllowed("ReadLedger", ledger.Id, ct) || !await authorizer.IsAllowed("ReadLegalEntity", ledger.LegalEntityId, ct)) throw new UnauthorizedAccessException("Financial context access denied.");
                if (rebuild)
                {
                    if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new InvalidOperationException("An audit actor is required.");
                    await using var barrier = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@ledger::text,7355))",c,tx);
                    barrier.Parameters.AddWithValue("ledger",ledger.Id); await barrier.ExecuteNonQueryAsync(ct);
                    await using var previous = new NpgsqlCommand("SELECT ledger_id, actor, reason FROM gl.balance_rebuild_receipts WHERE command_id=@id",c,tx);
                    previous.Parameters.AddWithValue("id",request!.CommandId);
                    bool replay;
                    await using (var reader = await previous.ExecuteReaderAsync(ct))
                    {
                        replay = await reader.ReadAsync(ct);
                        if (replay && (reader.GetGuid(0)!=ledger.Id || reader.GetString(1)!=actor.ActorId || reader.GetString(2)!=request.Reason.Trim()))
                            throw new InvalidOperationException("Rebuild command belongs to another request or actor.");
                    }
                    if (!replay)
                    {
                        await using var replace = new NpgsqlCommand("DELETE FROM gl.ledger_account_balances WHERE ledger_id=@ledger; INSERT INTO gl.ledger_account_balances (ledger_id,fiscal_period_id,account_id,dimension_set_id,debit,credit) " + Direct + " ORDER BY fiscal_period_id,account_id,dimension_set_id",c,tx);
                        replace.Parameters.AddWithValue("ledger",ledger.Id); await replace.ExecuteNonQueryAsync(ct);
                        await using var receipt = new NpgsqlCommand("INSERT INTO gl.balance_rebuild_receipts VALUES (@id,@ledger,@actor,@reason,@at)",c,tx);
                        receipt.Parameters.AddWithValue("id",request.CommandId); receipt.Parameters.AddWithValue("ledger",ledger.Id); receipt.Parameters.AddWithValue("actor",actor.ActorId);
                        receipt.Parameters.AddWithValue("reason",request.Reason.Trim()); receipt.Parameters.AddWithValue("at",clock.GetUtcNow()); await receipt.ExecuteNonQueryAsync(ct);
                    }
                }
                await using var check = new NpgsqlCommand("WITH actual AS ("+Direct+") SELECT count(*) FROM actual a FULL JOIN (SELECT * FROM gl.ledger_account_balances WHERE ledger_id=@ledger) c USING (ledger_id,fiscal_period_id,account_id,dimension_set_id) WHERE coalesce(a.debit,0)<>coalesce(c.debit,0) OR coalesce(a.credit,0)<>coalesce(c.credit,0)",c,tx);
                check.Parameters.AddWithValue("ledger",ledger.Id); var differences = Convert.ToInt64(await check.ExecuteScalarAsync(ct));
                var count = await db.LedgerAccountBalances.CountAsync(x=>x.LedgerId==ledger.Id,ct);
                await tx.CommitAsync(ct); return new(ledger.Id,differences,count);
            }
            catch(Exception ex) when(rebuild && attempt<3 && Retry(ex)) { }
        }
    }
    private static bool Retry(Exception ex) => ex is PostgresException { SqlState: "40001" or "40P01" or "23505" } || ex.InnerException is not null && Retry(ex.InnerException);
}
