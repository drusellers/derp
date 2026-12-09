using DERP.Abstractions.Resources;

namespace DERP.ModuleDeclarations;

public static class FunctionalDesignProjections
{
    public static IReadOnlyList<ResourceProjectionDefinition> All { get; } = Array.AsReadOnly<ResourceProjectionDefinition>(
    [
        new ResourceProjectionDefinition("functional-design.plan", "Functional design plan", ["functional-design.sessions", "functional-design.definitions", "configuration.entries", "gl.accounts", "customers.addresses"], "Exact supported targets and prerequisites only; requires fresh review before apply.") { Owner = "DERP.FunctionalDesign" },
    ]);
}
