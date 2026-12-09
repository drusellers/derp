using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class FunctionalDesignResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("functional-design.definitions", "DERP.FunctionalDesign", "Functional design definitions", DataClass.Configuration, "Versioned published Markdown interviews and exact supported bindings", "Definition ID + version", [], "Definitions recording intent do not imply an executable adapter."),
        R("functional-design.sessions", "DERP.FunctionalDesign", "Functional design sessions", Transaction, "Answers, reviews and retained decisions", "Session and command UUIDs", ["functional-design.definitions"], "An interview is not operational settings storage."),
        R("functional-design.evidence", "DERP.FunctionalDesign", "Functional design operation evidence", Transaction, "Immutable decision/application receipts", "Command/receipt UUID", ["functional-design.sessions"], "Reviewed apply requires a fresh authorized fingerprint; no generic policy overwrite.", "functional-design.sessions"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
