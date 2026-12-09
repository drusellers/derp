using System.Linq.Expressions;
using DERP.Abstractions.Events;

namespace DERP.EventManagement;

public sealed class DenyEventResourceVisibility : IEventResourceVisibility
{
    public Task<EventResourceReadScope> ReadScope(CancellationToken ct = default) => Task.FromResult(new EventResourceReadScope());
}
/// <summary>Only for explicitly trusted local/development hosts with database-wide business access.</summary>
public sealed class TrustedLocalEventResourceVisibility : IEventResourceVisibility
{
    public Task<EventResourceReadScope> ReadScope(CancellationToken ct = default) => Task.FromResult(new EventResourceReadScope(true, true));
}

internal sealed class EventAccessBoundary(EventDbContext db, IEventScopeProvider scope, IEventResourceVisibility resources)
{
    public void RequireLocal()
    {
        if (!scope.Scope.IsLocal) throw new UnauthorizedAccessException("Unsupported event deployment scope.");
    }
    public async Task<IQueryable<EventMessage>> Readable(CancellationToken ct)
    {
        RequireLocal();
        var query = db.Events.Where(e => e.ScopeId == "local" && e.TenantId == null && e.LegalEntityId == null);
        var policy = await resources.ReadScope(ct);
        var allowed = policy.Allowed ?? [];
        if (allowed.Count > 256 || allowed.Any(a => a.EntityId == Guid.Empty || string.IsNullOrWhiteSpace(a.EntityType) || a.EntityType.Length > 200))
            throw new UnauthorizedAccessException("Invalid trusted event-resource boundary.");
        if (!policy.Unlinked) query = query.Where(e => db.EntityReferences.Any(r => r.EventId == e.Id));
        if (policy.AllResources) return query;
        // SQL predicate precedes every count, join, pagination, metric and causal traversal.
        var parameter = Expression.Parameter(typeof(EventEntityLink), "link");
        Expression permitted = Expression.Constant(false);
        foreach (var group in allowed.GroupBy(r => r.EntityType, StringComparer.Ordinal))
        {
            var ids = group.Select(r => r.EntityId).Distinct().ToArray();
            var match = Expression.AndAlso(Expression.Equal(Expression.Property(parameter, nameof(EventEntityLink.EntityType)), Expression.Constant(group.Key)),
                Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)], Expression.Constant(ids), Expression.Property(parameter, nameof(EventEntityLink.EntityId))));
            permitted = Expression.OrElse(permitted, match);
        }
        var denied = db.EntityReferences.Where(Expression.Lambda<Func<EventEntityLink, bool>>(Expression.Not(permitted), parameter));
        return query.Where(e => !denied.Any(r => r.EventId == e.Id));
    }
}
