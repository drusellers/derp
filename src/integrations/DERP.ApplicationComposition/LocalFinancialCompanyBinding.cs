using DERP.Abstractions;
using DERP.Onboarding;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.ApplicationComposition;

/// <summary>Host-only association check. GL remains usable without onboarding tables or a learning session.</summary>
public sealed class LocalFinancialCompanyBinding(NpgsqlDataSource source) : IFinancialCompanyBinding
{
    public async Task RequireCompatible(Guid legalEntityId, CancellationToken cancellationToken = default)
    {
        var bound = await GetCompanyId(cancellationToken);
        if (bound is not null && bound != legalEntityId)
            throw new InvalidOperationException("The financial legal entity must match the persisted database company binding. Rebinding existing books is not supported.");
    }

    public async Task<Guid?> GetCompanyId(CancellationToken cancellationToken = default)
    {
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var probe = new NpgsqlCommand("SELECT to_regclass('onboarding.local_company_binding') IS NOT NULL", connection);
        if (await probe.ExecuteScalarAsync(cancellationToken) is not true) return null;
        await using var db = new OnboardingDbContext(new DbContextOptionsBuilder<OnboardingDbContext>().UseNpgsql(connection).Options);
        var binding = await db.CompanyBindings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return binding?.CompanyId;
    }
}
