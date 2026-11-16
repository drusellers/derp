using Microsoft.EntityFrameworkCore;
using Npgsql;
using DERP.Onboarding;

namespace DERP.Migrations.Tests;

public sealed class OnboardingRetentionTests
{
    [Test]
    public async Task Snapshots_and_binding_are_immutable_and_history_cannot_be_truncated()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString); await admin.OpenAsync();
        var name = "derp_onboarding_migration_" + Guid.NewGuid().ToString("N");
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin)) await command.ExecuteNonQueryAsync();
        try
        {
            settings.Database = name;
            await using var db = new OnboardingDbContext(ModuleContexts.Options<OnboardingDbContext>(OnboardingDbContext.Schema, settings.ConnectionString));
            await db.Database.MigrateAsync();
            var company = Guid.NewGuid(); var id = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO onboarding.onboarding (id,company_id,status,definition_snapshot,definition_hash,created_at,version)
                VALUES ({id},{company},1,'[]','hash',now(),{Guid.NewGuid()});
                INSERT INTO onboarding.local_company_binding (id,company_id) VALUES (1,{company});
                """);
            foreach (var sql in new[] {
                "UPDATE onboarding.onboarding SET definition_hash = 'changed'",
                "DELETE FROM onboarding.onboarding",
                "UPDATE onboarding.local_company_binding SET company_id = gen_random_uuid()",
                "TRUNCATE onboarding.onboarding_entry CASCADE",
                "TRUNCATE onboarding.onboarding_operation" })
            {
                var error = Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
                Assert.That(error!.SqlState, Is.EqualTo("23514"));
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
        }
    }
}
