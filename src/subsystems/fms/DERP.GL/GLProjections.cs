using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class GLProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("gl.balance", "Account balances and ledger", ["gl.accounts", "gl.journals", "gl.postings"], "Posted financial projection, not editable balances.") { Owner = "DERP.GL" },
    ]);
}
