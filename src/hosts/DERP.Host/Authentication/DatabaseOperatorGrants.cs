using System.Collections.Frozen;
using DERP.DatabaseAdministration;

namespace DERP.Web.Authentication;

/// <summary>Deployment-owned grants. The database configuration provider cannot grant DBA access.</summary>
public sealed class DatabaseOperatorGrants
{
    private readonly FrozenDictionary<Guid, FrozenSet<string>> grants;

    private DatabaseOperatorGrants(Dictionary<Guid, FrozenSet<string>> grants) => this.grants = grants.ToFrozenDictionary();

    public static DatabaseOperatorGrants Read(IConfiguration startup)
    {
        var grants = new Dictionary<Guid, FrozenSet<string>>();
        foreach (var entry in startup.GetSection("DatabaseAdministration:Grants").GetChildren())
        {
            var permissions = entry.GetChildren().Select(child => child.Value ?? "").ToFrozenSet(StringComparer.Ordinal);
            if (!Guid.TryParseExact(entry.Key, "D", out var id) || id == Guid.Empty || entry.Value is not null ||
                permissions.Any(permission => !DatabasePermissions.All.Contains(permission)) || !grants.TryAdd(id, permissions))
                throw new InvalidOperationException("Invalid DatabaseAdministration:Grants configuration.");
        }
        return new(grants);
    }

    public bool Allows(Guid user, string permission) =>
        grants.TryGetValue(user, out var permissions) && permissions.Contains(permission);
}
