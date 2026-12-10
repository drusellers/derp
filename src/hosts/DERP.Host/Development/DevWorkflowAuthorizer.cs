using DERP.Abstractions;
namespace DERP.Web.Development;

/// <summary>Deliberately permissive local dev/test adapter, not a production authorization policy.</summary>
public sealed class DevWorkflowAuthorizer : IOperationAuthorizer
{
    public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(true);
}
