namespace DERP.Abstractions;

/// <summary>
/// Represents the current DERP user, when a request or workflow is acting as a person.
/// Business modules should depend on this abstraction instead of referencing DERP.IAM directly.
/// </summary>
public interface ICurrentUser : ICurrentActor
{
    Guid? UserId { get; }

    string? UserName { get; }

    string? DisplayName { get; }

    bool IsAuthenticated { get; }
}
