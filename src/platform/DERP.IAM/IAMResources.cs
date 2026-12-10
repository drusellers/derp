using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class IAMResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("iam.users", "DERP.IAM", "Users and authentication links", Master, "User identities and owned authentication methods", "User/identity UUID", [], "Security-sensitive; descriptive inventory only, no public identity or credential API."),
        R("iam.authentication-state", "DERP.IAM", "Authentication bootstrap and sessions", Master, "Immutable one-time bootstrap and revocable hashed session references", "Singleton bootstrap / session reference hash", ["iam.users"], "Sensitive operational security state; never expose hashes, credentials or session references through resource discovery.")
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
