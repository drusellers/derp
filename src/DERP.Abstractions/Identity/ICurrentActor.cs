namespace DERP.Abstractions;

/// <summary>
/// Represents the logical actor responsible for an operation.
/// This minimal abstraction is safe for shared infrastructure such as auditing.
/// </summary>
public interface ICurrentActor
{
    string ActorId { get; }
}
