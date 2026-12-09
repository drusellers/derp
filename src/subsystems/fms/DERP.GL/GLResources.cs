using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class GLResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("gl.accounts", "DERP.GL", "Chart of accounts", Master, "Stable posting-account identities", "UUID; unique account number", [], "An account is master data even when loaded as setup; posting restrictions still apply."),
        R("gl.periods", "DERP.GL", "Accounting periods", DataClass.Configuration, "Calendar-month definitions and posting locks", "UUID; fiscal year/month", [], "Closing is a command, not arbitrary period editing; does not change balances."),
        R("gl.period-history", "DERP.GL", "Period operation history", Transaction, "Retained create/close/reopen evidence", "Command UUID", ["gl.periods"], "Immutable evidence is distinct from current period configuration.", "gl.periods"),
        R("gl.journals", "DERP.GL", "Journals", Transaction, "Draft journal headers and lines", "UUID; journal number", ["gl.accounts", "gl.periods"], "Drafts are transaction data; posted journals cannot be edited."),
        R("gl.postings", "DERP.GL", "Postings", Transaction, "Immutable posted financial movements", "Posting UUID and journal reference", ["gl.journals", "gl.accounts"], "Created only through posting operations; no generic CRUD.", "gl.journals"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
