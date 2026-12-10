namespace DERP.Abstractions.Runtime;

/// <summary>Immutable process-lifetime hosting identity; business operations do not branch on roles.</summary>
public interface IRuntimeContext
{
    string InstanceId { get; }
    IReadOnlySet<string> ActiveRoles { get; }
    bool HasRole(string role);
}
