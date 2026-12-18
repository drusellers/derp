using System.Security.Claims;
using DERP.Abstractions;
namespace DERP.Web.Authentication;

/// <summary>Verified HTTP identity only. Service execution principals take precedence over this adapter.</summary>
public sealed class RequestIdentity(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;
    public Guid? UserId => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string? UserName => IsAuthenticated ? Principal?.Identity?.Name : null;
    public string? DisplayName => IsAuthenticated ? Principal?.FindFirstValue("derp:display") : null;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && UserId is not null;
    public string ActorId => IsAuthenticated ? UserId!.Value.ToString("D")
        : Principal?.FindFirstValue("derp:actor") == "trusted-local-mcp" ? "trusted-local-mcp"
        : throw new InvalidOperationException("An authenticated request identity is required.");
}

/// <summary>NOT resource authorization. Authenticated people retain the local workbench permissions.</summary>
public sealed class AuthenticatedWorkbenchAuthorizer(IHttpContextAccessor accessor, DatabaseOperatorGrants databaseGrants) : IOperationAuthorizer
{
    public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default)
    {
        var user = accessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return Task.FromResult(false);
        if (!operation.StartsWith("database.", StringComparison.Ordinal)) return Task.FromResult(true);
        return Task.FromResult(Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            && databaseGrants.Allows(id, operation));
    }
}
