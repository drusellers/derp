using DERP.Abstractions.Onboarding;
using DERP.Onboarding;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Web.Onboarding;

/// <summary>Explicit local database/company association. Does not make GL or FDD multi-tenant.</summary>
public sealed class LocalCompanyBinding(Guid companyId, NpgsqlDataSource source) : IOnboardingDatabaseBinding
{
    public Guid CompanyId => companyId;
    public async Task<bool> Allows(Guid company, bool requirePersisted, CancellationToken ct)
    {
        if (companyId == Guid.Empty || company != companyId) return false;
        await using var db = new OnboardingDbContext(new DbContextOptionsBuilder<OnboardingDbContext>().UseNpgsql(source, pg => pg.UseParadeDb()).Options);
        var saved = await db.CompanyBindings.AsNoTracking().SingleOrDefaultAsync(ct);
        return saved is null ? !requirePersisted : saved.CompanyId == company;
    }
    public async Task Require(Guid company, CancellationToken ct)
    {
        if (!await Allows(company, true, ct)) throw new UnauthorizedAccessException("The operational database is not bound to this company.");
    }
}
