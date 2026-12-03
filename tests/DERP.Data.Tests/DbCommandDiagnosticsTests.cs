using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DERP.Data.Tests;

[NonParallelizable]
public sealed class DbCommandDiagnosticsTests
{
    private DbContextOptions<TestDerpDbContext> options = null!;
    [SetUp]
    public async Task SetUp()
    {
        var connection = new NpgsqlConnectionStringBuilder(TestConnectionStrings.Default)
        { Database = "derp_sql_diagnostics_" + Guid.NewGuid().ToString("N") };
        options = new DbContextOptionsBuilder<TestDerpDbContext>().UseDerpDatabase(new DerpDataOptions
        { ConnectionString = connection.ConnectionString, EnableRetryOnFailure = false }).Options;
        using var db = new TestDerpDbContext(options);
        await db.Database.EnsureCreatedAsync();
    }
    [TearDown]
    public async Task TearDown()
    {
        using var db = new TestDerpDbContext(options);
        await db.Database.EnsureDeletedAsync(); // Only the uniquely generated disposable database above.
    }

    [Test]
    public async Task Central_interceptor_observes_sync_async_reader_scalar_and_nonquery_without_retaining_SQL()
    {
        var tags = new ConcurrentBag<Dictionary<string, object?>>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "DERP.Data",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = a => tags.Add(a.TagObjects.ToDictionary())
        };
        ActivitySource.AddActivityListener(listener);
        using var db = new TestDerpDbContext(options);
        using var capture = DbRequestDiagnostics.Begin();
        Assert.That(db.Database.SqlQuery<int>($"SELECT {123}::int AS \"Value\"").Single(), Is.EqualTo(123));
        Assert.That(await db.Database.SqlQuery<int>($"SELECT {456}::int AS \"Value\"").SingleAsync(), Is.EqualTo(456));
        db.Database.ExecuteSqlRaw("SELECT 1");
        await db.Database.ExecuteSqlRawAsync("SELECT 1");
        var raw = db.GetService<IRawSqlCommandBuilder>().Build("SELECT 1");
        var parameters = new RelationalCommandParameterObject(db.GetService<IRelationalConnection>(), null, null, db,
            db.GetService<IRelationalCommandDiagnosticsLogger>());
        raw.ExecuteScalar(parameters);
        await raw.ExecuteScalarAsync(parameters);
        var summary = capture.Snapshot();
        Assert.That(summary.CommandCount, Is.EqualTo(6));
        Assert.That(summary.IncompleteCount, Is.Zero);
        Assert.That(summary.DurationMs, Is.GreaterThanOrEqualTo(0));
        Assert.That(summary.PotentialDuplicates, Is.GreaterThanOrEqualTo(1));
        Assert.That(tags.Select(t => t["db.command.kind"]), Is.EquivalentTo(new[] { "reader", "reader", "nonquery", "nonquery", "scalar", "scalar" }));
        var json = JsonSerializer.Serialize(tags);
        Assert.That(json, Does.Not.Contain("SELECT").And.Not.Contain("@p0"));
        Assert.That(tags.All(t => t.Keys.All(k => k is "db.command.kind" or "db.query.fingerprint" or "db.duration_ms")), Is.True);
        Assert.That(tags.All(t => t["db.query.fingerprint"] is string { Length: 64 }), Is.True);
    }

    [Test]
    public async Task Errors_cancellation_and_limits_are_explicit_and_do_not_leave_pending_commands()
    {
        using var db = new TestDerpDbContext(options);
        using var capture = DbRequestDiagnostics.Begin();
        Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("SELECT 1/0"));
        using (var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100)))
            Assert.ThrowsAsync<OperationCanceledException>(() => db.Database.ExecuteSqlRawAsync("SELECT pg_sleep(30)", cancel.Token));
        Assert.That(capture.Snapshot().FailedCount, Is.EqualTo(1));
        Assert.That(capture.Snapshot().CancelledCount, Is.EqualTo(1));
        for (var n = 0; n < 260; n++)
        {
            // Trusted loop integers intentionally produce distinct templates to exercise the bounded fingerprint set.
            var sql = "SELECT " + n.ToString(global::System.Globalization.CultureInfo.InvariantCulture);
            await db.Database.ExecuteSqlRawAsync(sql);
        }
        Assert.That(capture.Snapshot().CommandCount, Is.EqualTo(262));
        Assert.That(capture.Snapshot().Truncated, Is.True);
        Assert.That(capture.Snapshot().IncompleteCount, Is.Zero);
    }

    [Test]
    public async Task Observation_is_opt_in_and_scopes_do_not_mix_across_nested_or_concurrent_requests()
    {
        var observed = 0;
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "DERP.Data",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = _ => Interlocked.Increment(ref observed)
        };
        ActivitySource.AddActivityListener(listener);
        using var db = new TestDerpDbContext(options);
        await db.Database.ExecuteSqlRawAsync("SELECT 1");
        Assert.That(observed, Is.Zero);
        using (var outer = DbRequestDiagnostics.Begin())
        {
            await db.Database.ExecuteSqlRawAsync("SELECT 1");
            using (var inner = DbRequestDiagnostics.Begin())
            {
                await db.Database.ExecuteSqlRawAsync("SELECT 1");
                Assert.That(inner.Snapshot().CommandCount, Is.EqualTo(1));
            }
            Assert.That(outer.Snapshot().CommandCount, Is.EqualTo(1));
            await db.Database.ExecuteSqlRawAsync("SELECT 1");
            Assert.That(outer.Snapshot().CommandCount, Is.EqualTo(2));
        }
        async Task<int> Request()
        {
            using var context = new TestDerpDbContext(options);
            using var scope = DbRequestDiagnostics.Begin();
            await context.Database.ExecuteSqlRawAsync("SELECT 1");
            return scope.Snapshot().CommandCount;
        }
        Assert.That(await Task.WhenAll(Request(), Request()), Is.EqualTo(new[] { 1, 1 }));
        var before = observed;
        await db.Database.ExecuteSqlRawAsync("SELECT 1");
        Assert.That(observed, Is.EqualTo(before));
    }
}
