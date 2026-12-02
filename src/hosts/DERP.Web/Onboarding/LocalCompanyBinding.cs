using DERP.Abstractions.Onboarding;
using DERP.Onboarding;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Web.Onboarding;

/// <summary>Explicit local database/company association. Does not make GL or FDD multi-tenant.</summary>
public sealed class LocalCompanyBinding(Guid companyId, NpgsqlDataSource source) : IOnboardingDatabaseBinding
{
    // Optional legacy restriction; the database binding is authoritative when absent.
    public Guid CompanyId => companyId;
    public async Task<Guid> Resolve(CancellationToken ct = default)
    {
        await using var db = new OnboardingDbContext(new DbContextOptionsBuilder<OnboardingDbContext>().UseNpgsql(source, pg => pg.UseParadeDb()).Options);
        var saved = await db.CompanyBindings.AsNoTracking().SingleOrDefaultAsync(ct);
        // An explicit legacy bootstrap value remains a restriction, never a rebind.
        if (companyId != Guid.Empty && saved is not null && saved.CompanyId != companyId)
            throw new UnauthorizedAccessException("The configured company does not match this database.");
        return saved?.CompanyId ?? companyId;
    }
    public async Task<bool> Allows(Guid company, bool requirePersisted, CancellationToken ct)
    {
        var resolved = await Resolve(ct);
        if (resolved == Guid.Empty || company != resolved) return false;
        await using var db = new OnboardingDbContext(new DbContextOptionsBuilder<OnboardingDbContext>().UseNpgsql(source, pg => pg.UseParadeDb()).Options);
        var saved = await db.CompanyBindings.AsNoTracking().SingleOrDefaultAsync(ct);
        return saved is null ? !requirePersisted : saved.CompanyId == company;
    }
    public async Task Require(Guid company, CancellationToken ct)
    {
        if (!await Allows(company, true, ct)) throw new UnauthorizedAccessException("The operational database is not bound to this company.");
    }
}
