using DERP.Abstractions;
using DERP.GL;
using Npgsql;

namespace DERP.Testing;

/// <summary>Explicit business setup for existing posting fixtures, never an automatic production default.</summary>
internal static class AccountingPeriodTestSetup
{
    internal static async Task CreateYear(string connectionString, int year = 2026)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        await CreateBooks(source);
        var periods = new GlPeriodOperations(source, TimeProvider.System, new Actor(), new Allow());
        await periods.CreateYear(Guid.NewGuid(), year);
        foreach (var period in await periods.List(year))
            await periods.Open(Guid.NewGuid(), period.Id, period.Version, "Explicitly open fixture month");
    }
    internal static async Task CreateBooks(string connectionString, Guid? legalEntityId = null)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        await CreateBooks(source, legalEntityId);
    }
    internal static async Task CreateBooks(NpgsqlDataSource source, Guid? legalEntityId = null)
    {
        var books = new FinancialBooksOperations(source, TimeProvider.System, new Actor(), new Allow());
        if (await books.Get() is { } existing)
        {
            if (legalEntityId is { } id && existing.LegalEntity.Id != id) throw new InvalidOperationException("Fixture company mismatch.");
            return;
        }
        await books.Initialize(new(
            Guid.Parse("f0600000-0000-0000-0000-000000000001"), legalEntityId ?? Guid.Parse("f0600000-0000-0000-0000-000000000002"), "Test company",
            Guid.Parse("f0600000-0000-0000-0000-000000000003"), "Test primary ledger",
            Guid.Parse("f0600000-0000-0000-0000-000000000004"), "Test chart",
            Guid.Parse("f0600000-0000-0000-0000-000000000005"), "Calendar year"));
    }
    private sealed class Actor : ICurrentActor { public string ActorId => "period-test-setup"; }
    private sealed class Allow : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
