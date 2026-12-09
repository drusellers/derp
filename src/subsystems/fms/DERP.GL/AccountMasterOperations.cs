using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed record CreateAccount(Guid Id, string Number, string Name, AccountType Type, bool IsActive = true, Guid? LedgerId = null);
public sealed record UpdateAccount(Guid Id, Guid? ExpectedVersion = null, string? Name = null, bool? IsActive = null,
    string? Number = null, AccountType? Type = null);
public sealed record AccountListQuery(bool IncludeInactive = false, AccountType? Type = null, int Limit = 1000, int Offset = 0);
public sealed record AccountSummary(Guid Id, string Number, string Name, AccountType Type, bool IsActive);

/// <summary>Chart maintenance shared by hosts. Existing GL posting/control-account guards remain authoritative.</summary>
public sealed class AccountMasterOperations(GlDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<AccountSummary>> List(AccountListQuery query, CancellationToken ct = default)
    {
        await Require("ReadAccount", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0 || query.Type is { } type && !Enum.IsDefined(type))
            throw new ArgumentException("Invalid account query bounds or type.");
        var rows = await db.Accounts.AsNoTracking().Where(a => query.IncludeInactive || a.IsActive)
            .Where(a => query.Type == null || a.Type == query.Type).OrderBy(a => a.Number).ThenBy(a => a.Id)
            .Skip(query.Offset).Take(query.Limit).Select(a => new AccountSummary(a.Id, a.Number, a.Name, a.Type, a.IsActive)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadAccount", row.Id, ct);
        return rows.AsReadOnly();
    }
    public async Task<Account?> Get(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("An account ID is required.");
        await Require("ReadAccount", id, ct);
        return await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
    }
    public async Task<Account> GetByNumber(string number, CancellationToken ct = default)
    {
        await Require("ReadAccount", Guid.Empty, ct);
        var row = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Number == number, ct)
            ?? throw new KeyNotFoundException($"Account '{number}' was not found.");
        await Require("ReadAccount", row.Id, ct);
        return row;
    }
    public async Task<Account> Create(CreateAccount request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A stable new-record UUID is required.");
        await Require("MaintainAccount", request.Id, ct);
        var ledger = await FinancialContextResolver.Ledger(db, request.LedgerId, ct);
        await Require("ConfigureLedger", ledger.Id, ct);
        var row = new Account(request.Number, request.Name, request.Type, ledger.ChartOfAccountsId) { Id = request.Id };
        if (!request.IsActive) row.Deactivate();
        db.Accounts.Add(row); await db.SaveChangesAsync(ct); return row;
    }
    public async Task<Account> Update(UpdateAccount request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("An account ID is required.");
        await Require("MaintainAccount", request.Id, ct);
        if (request.Name is null && request.IsActive is null && request.Number is null && request.Type is null)
            throw new ArgumentException("Supply at least one field to update.");
        var row = await db.Accounts.SingleOrDefaultAsync(a => a.Id == request.Id, ct) ?? throw new KeyNotFoundException("Account was not found.");
        if (request.ExpectedVersion is { } version && (version == Guid.Empty || row.Version != version)) throw new DbUpdateConcurrencyException("The account changed. Reload it.");
        if (request.Number is { } number && number != row.Number || request.Type is { } type && type != row.Type)
            throw new ArgumentException("An existing account's number and type cannot be changed.");
        if (request.Name is { } name) row.Rename(name);
        if (request.IsActive is true) row.Activate(); else if (request.IsActive is false) row.Deactivate();
        await db.SaveChangesAsync(ct); return row;
    }
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Account access denied.");
    }
}
