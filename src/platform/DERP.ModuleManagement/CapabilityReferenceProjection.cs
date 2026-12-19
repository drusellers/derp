using DERP.Abstractions.Modules;

namespace DERP.ModuleManagement;

internal static class CapabilityReferenceProjection
{
    public static CapabilityReference Build(ModuleRegistry registry, ModuleDefinition? module)
    {
        var permissions = registry.All.SelectMany(m => m.Permissions.Select(p => new CapabilityPermissionReference(m.QualifiedKey, p.Id, p.Description)))
            .ToDictionary(p => p.Id, StringComparer.Ordinal);
        var modules = module is null ? registry.All : [module];
        var referenceModules = modules.OrderBy(m => m.QualifiedKey, StringComparer.Ordinal).Select(m =>
            new CapabilityReferenceModule(m.QualifiedKey, m.Key, m.Name,
                m.Operations.Count(o => o.BusinessCapabilityId is not null),
                m.Operations.Count(o => o.BusinessCapabilityId is null && !o.IsInfrastructure),
                m.Operations.Count(o => o.IsInfrastructure)));
        var entries = registry.BusinessCapabilities.Where(c => module is null || c.ModuleKey == module.QualifiedKey)
            .Select(c => new CapabilityReferenceEntry(c.ModuleKey, c.Capability, Freeze(c.Operations.Select(Describe))));
        return new(1, Freeze(referenceModules), Freeze(entries));

        CapabilityOperationReference Describe(ModuleOperationDefinition operationDefinition) => new(
            operationDefinition.Id, operationDefinition.Name, operationDefinition.Kind,
            Freeze(operationDefinition.Permissions.Order(StringComparer.Ordinal).Select(id => permissions[id])),
            Freeze(operationDefinition.EventReferences.OrderBy(e => e.EventType, StringComparer.Ordinal).ThenBy(e => e.SubscriptionKey, StringComparer.Ordinal)));
    }

    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> rows) => Array.AsReadOnly(rows.ToArray());
}
