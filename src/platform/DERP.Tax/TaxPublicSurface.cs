using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class TaxPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Tax.ITaxProvider), "tax.calculate", "Calculate tax",
            "Calculate a provider quote; no remittance, commitment or document posting. The owning workflow supplies its authorization context.",
            ModuleOperationKind.Query, nameof(global::DERP.Tax.ITaxProvider.Calculate),
            [typeof(global::DERP.Tax.TaxRequest), typeof(CancellationToken)])
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [

    ]);
}
