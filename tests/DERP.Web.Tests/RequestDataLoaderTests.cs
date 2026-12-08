using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Tests;

public sealed class RequestDataLoaderTests
{
    private sealed record Result(int Value);
    private sealed class Authorizer : IOperationAuthorizer
    {
        public bool Allowed = true;
        public int Calls;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        { Interlocked.Increment(ref Calls); return Task.FromResult(Allowed); }
    }

    [Test]
    public async Task Concurrent_equivalent_reads_reuse_results_but_authorize_every_call_and_different_reads_are_serial()
    {
        var authorizer = new Authorizer();
        var loader = new RequestDataLoader(authorizer);
        var count = 0;
        var active = 0;
        async Task<Result> Fetch(CancellationToken ct)
        {
            Assert.That(Interlocked.Increment(ref active), Is.EqualTo(1), "Factories sharing a DbContext must not overlap.");
            try { await Task.Yield(); return new(Interlocked.Increment(ref count)); }
            finally { Interlocked.Decrement(ref active); }
        }
        var id = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => loader.GetAsync("ar.terms", id, "Read", id, Fetch, default)));
        Assert.That(count, Is.EqualTo(1));
        Assert.That(results.All(r => ReferenceEquals(r, results[0])), Is.True);
        Assert.That(authorizer.Calls, Is.EqualTo(10));
        Assert.That(loader.Snapshot().Hits, Is.EqualTo(9));
        await Task.WhenAll(Enumerable.Range(0, 10).Select(n => loader.GetAsync("ar.terms", n, "Read", id, Fetch, default)));
        Assert.That(count, Is.EqualTo(11));
        authorizer.Allowed = false;
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => loader.GetAsync("ar.terms", id, "Read", id, Fetch, default));
        Assert.That(count, Is.EqualTo(11));
        Assert.That(loader.Snapshot().Hits, Is.EqualTo(9));
    }

    [Test]
    public async Task Keys_include_query_parameters_types_permission_and_resource_and_never_cross_requests()
    {
        var authorizer = new Authorizer();
        var loader = new RequestDataLoader(authorizer);
        var calls = 0;
        Task<Result> Fetch(CancellationToken _) => Task.FromResult(new Result(++calls));
        var id = Guid.NewGuid();
        await loader.GetAsync("a", 1, "Read", id, Fetch, default);
        await loader.GetAsync("b", 1, "Read", id, Fetch, default);
        await loader.GetAsync("a", 2, "Read", id, Fetch, default);
        await loader.GetAsync("a", "1", "Read", id, Fetch, default);
        await loader.GetAsync("a", 1, "Other", id, Fetch, default);
        await loader.GetAsync("a", 1, "Read", Guid.NewGuid(), Fetch, default);
        await new RequestDataLoader(authorizer).GetAsync("a", 1, "Read", id, Fetch, default);
        Assert.That(calls, Is.EqualTo(7));
    }

    [Test]
    public async Task Failed_and_cancelled_reads_are_not_cached_and_factories_cannot_reenter()
    {
        var loader = new RequestDataLoader(new Authorizer());
        var id = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(() => loader.GetAsync<int, Result>("a", 1, "Read", id,
            _ => Task.FromException<Result>(new InvalidOperationException("private")), default));
        using var cancel = new CancellationTokenSource();
        Assert.ThrowsAsync<OperationCanceledException>(() => loader.GetAsync("a", 1, "Read", id, _ =>
        { cancel.Cancel(); return Task.FromResult(new Result(1)); }, cancel.Token));
        var result = await loader.GetAsync("a", 1, "Read", id, _ => Task.FromResult(new Result(2)), default);
        Assert.That(result.Value, Is.EqualTo(2));
        Assert.That(loader.Snapshot().Misses, Is.EqualTo(3));
        Assert.ThrowsAsync<InvalidOperationException>(() => loader.GetAsync("recursive", 2, "Read", id,
            ct => loader.GetAsync("nested", 3, "Read", id, _ => Task.FromResult(new Result(3)), ct), default));
    }

    [Test]
    public async Task Capacity_is_bounded_without_failing_reads()
    {
        var loader = new RequestDataLoader(new Authorizer());
        var id = Guid.NewGuid();
        for (var n = 0; n < 130; n++)
            Assert.That((await loader.GetAsync("a", n, "Read", id, _ => Task.FromResult(new Result(n)), default)).Value, Is.EqualTo(n));
        Assert.That(loader.Snapshot().CapacityExceeded, Is.True);
        await loader.GetAsync("a", 129, "Read", id, _ => Task.FromResult(new Result(129)), default);
        Assert.That(loader.Snapshot().Misses, Is.EqualTo(131));
    }
}
