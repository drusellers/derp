namespace DERP.Abstractions.Events;

/// <summary>Trusted host authorization boundary, never accepted from administrative filters/bodies.
/// An event is readable only when every linked entity is allowed. V1 bounded allowlists are not production tenancy/RLS.</summary>
public sealed record EventResourceReadScope(bool AllResources = false, bool Unlinked = false,
    IReadOnlyList<EventEntityReference>? Allowed = null);
public interface IEventResourceVisibility
{
    Task<EventResourceReadScope> ReadScope(CancellationToken ct = default);
}
