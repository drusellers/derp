using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.PaymentTerms;

public sealed record DefinePaymentTerm(Guid Id, string Code, string Description, PaymentTermKind Kind, int Days);

/// <summary>Shared catalog setup only. Defining a term never changes defaults, captured terms or due dates.</summary>
public sealed class PaymentTermOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<PaymentTerm>> List(CancellationToken ct = default)
    {
        await Require("ReadPaymentTerms", ct);
        await using var db = Context();
        return await db.Terms.AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct);
    }

    public async Task<PaymentTerm> Create(DefinePaymentTerm request, CancellationToken ct = default)
    {
        await Require("CreatePaymentTerm", ct);
        if (request.Id == Guid.Empty) throw new ArgumentException("Reload the new payment-term form.");
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200)
            throw new ArgumentException("A valid audit actor is required.");
        var term = new PaymentTerm(request.Code, request.Description, request.Kind, request.Days) { Id = request.Id };
        await using var db = Context();
        if (await db.Terms.AsNoTracking().SingleOrDefaultAsync(t => t.Id == request.Id, ct) is { } previous)
            return Match(previous, term);
        db.Terms.Add(term);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            // Concurrent/replayed submissions are safe only for the same definition UUID and payload.
            await using var fresh = Context();
            if (await fresh.Terms.AsNoTracking().SingleOrDefaultAsync(t => t.Id == request.Id, ct) is { } saved)
                return Match(saved, term);
            throw new ArgumentException("That payment-term code already exists. Use the existing term or choose a new code.", ex);
        }
        return term;
    }

    private PaymentTermsDbContext Context() => new(new DbContextOptionsBuilder<PaymentTermsDbContext>()
        .UseNpgsql(source).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);

    private static PaymentTerm Match(PaymentTerm saved, PaymentTerm requested)
    {
        if (saved.Code != requested.Code || saved.Description != requested.Description || saved.Kind != requested.Kind || saved.Days != requested.Days)
            throw new InvalidOperationException("This payment-term submission already created a different definition. Reload before creating another.");
        return saved;
    }
    private async Task Require(string operation, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, Guid.Empty, ct))
            throw new UnauthorizedAccessException("Payment-term setup permission denied.");
    }
}
