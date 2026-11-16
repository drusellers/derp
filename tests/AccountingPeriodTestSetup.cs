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
        await new GlPeriodOperations(source, TimeProvider.System, new Actor(), new Allow())
            .CreateYear(Guid.NewGuid(), year);
    }
    private sealed class Actor : ICurrentActor { public string ActorId => "period-test-setup"; }
    private sealed class Allow : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
