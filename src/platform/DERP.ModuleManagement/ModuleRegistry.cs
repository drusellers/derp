using System.Collections.Frozen;
using System.Text.RegularExpressions;
using DERP.Abstractions.Modules;

namespace DERP.ModuleManagement;

/// <summary>Read-only view of an owning module and its registered operations for one business intent.</summary>
public sealed record BusinessCapabilityRegistration(string ModuleKey, BusinessCapabilityDefinition Capability,
    IReadOnlyList<ModuleOperationDefinition> Operations);

/// <summary>Immutable semantic inventory. Never reads business data or executes an operation.</summary>
public sealed class ModuleRegistry
{
    private readonly FrozenDictionary<string, ModuleDefinition> byKey;
    private readonly FrozenDictionary<string, ModuleDefinition> byAssembly;
    private readonly IReadOnlyList<ModuleSurfaceContribution> surfaces;
    private readonly FrozenDictionary<BusinessCapabilityId, BusinessCapabilityRegistration> byCapabilityId;
    public IReadOnlyList<ModuleDefinition> All { get; }
    public IReadOnlyList<BusinessCapabilityRegistration> BusinessCapabilities { get; }

    public ModuleRegistry(IEnumerable<IModule> modules, IEnumerable<ModuleSurfaceContribution>? contributions = null)
    {
        var definitions = modules.Select(m => Freeze(m.Definition)).OrderBy(m => m.AssemblyName, StringComparer.Ordinal).ToArray();
        Unique(definitions.Select(m => m.Key), "module key");
        Unique(definitions.Select(m => m.QualifiedKey), "qualified module key");
        Unique(definitions.Select(m => m.AssemblyName), "assembly alias");
        byKey = definitions.ToFrozenDictionary(m => m.QualifiedKey, StringComparer.Ordinal);
        byAssembly = definitions.ToFrozenDictionary(m => m.AssemblyName, StringComparer.Ordinal);
        var resourceIds = definitions.SelectMany(m => m.Resources).Select(r => r.Id).ToArray();
        Unique(resourceIds, "business resource");
        var knownResources = resourceIds.ToHashSet(StringComparer.Ordinal);
        var projectionIds = definitions.SelectMany(m => m.Projections).Select(p => p.Id).ToArray();
        Unique(projectionIds, "projection");
        if (projectionIds.Any(knownResources.Contains)) throw new ArgumentException("Resource and projection identities must not overlap.");
        var operationIds = new HashSet<string>(StringComparer.Ordinal);
        var permissionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in definitions)
        {
            Key(module.Key);
            if (module.Subsystem is { } subsystem) { Key(subsystem.Key); Required(subsystem.Name); }
            Required(module.AssemblyName); Required(module.Name); Required(module.Description); Required(module.Category);
            Unique(module.Dependencies, "module dependency");
            Unique(module.CliRoots, "CLI root");
            Unique(module.Settings.Select(setting => setting.Key), "module setting");
            foreach (var setting in module.Settings)
            {
                Required(setting.Name); Required(setting.Type); Required(setting.Description);
                Required(setting.Scope); Required(setting.Default); Required(setting.Constraints); Required(setting.Maintenance);
                if (!Enum.IsDefined(setting.Kind)) throw new ArgumentException("Invalid module setting kind.");
                if (setting.Sensitive && setting.Default != "Not set")
                    throw new ArgumentException("Sensitive settings must not declare a default value.");
            }
            foreach (var root in module.CliRoots)
                if (root.Length > 200 || root.Split(' ').Any(segment => !Regex.IsMatch(segment, "^[a-z][a-z0-9-]*$")))
                    throw new ArgumentException("Invalid module CLI root.");
            if (module.Dependencies.Any(d => d == module.AssemblyName || !byAssembly.ContainsKey(d)))
                throw new ArgumentException($"Unknown or self dependency on {module.QualifiedKey}.");
            foreach (var resource in module.Resources)
            {
                if (!resource.Owner.Split(" / ", StringSplitOptions.None).Contains(module.AssemblyName, StringComparer.Ordinal)
                    || resource.Surfaces.Count != 0 || resource.RelatedResources.Any(id => !knownResources.Contains(id))
                    || resource.ParentResource is { } parent && !knownResources.Contains(parent))
                    throw new ArgumentException("Invalid business resource ownership or reference.");
            }
            foreach (var projection in module.Projections)
                if (projection.Owner != module.AssemblyName || projection.DerivedFrom.Count == 0
                    || projection.DerivedFrom.Any(id => !knownResources.Contains(id)) || projection.Surfaces.Count != 0)
                    throw new ArgumentException("Invalid projection ownership or source reference.");
            foreach (var permission in module.Permissions)
                if (string.IsNullOrWhiteSpace(permission.Id) || string.IsNullOrWhiteSpace(permission.Description) || !permissionIds.Add(permission.Id))
                    throw new ArgumentException("Permission definitions must be unique and descriptive.");
            foreach (var operation in module.Operations)
            {
                Required(operation.Id); Required(operation.Name); Required(operation.Description);
                if (!Enum.IsDefined(operation.Kind) || !operationIds.Add(operation.Id)
                    || operation.RequestType is null || operation.ResultType is null)
                    throw new ArgumentException("Operation definitions require unique identities and typed contracts.");
                if (operation.InterfaceExpectations.Select(e => e.Interface).Distinct().Count() != operation.InterfaceExpectations.Count
                    || operation.InterfaceExpectations.Any(e => !Enum.IsDefined(e.Interface) || !Enum.IsDefined(e.Expectation)
                        || e.Expectation != InterfaceExpectation.Required && string.IsNullOrWhiteSpace(e.Reason)))
                    throw new ArgumentException($"Invalid or duplicate interface expectation for {operation.Id}; exceptions require a reason.");
                if (operation.EventReferences.Distinct().Count() != operation.EventReferences.Count
                    || operation.EventReferences.Any(reference => !module.Events.Any(e => e.EventType == reference.EventType
                        && e.SubscriptionKey == reference.SubscriptionKey && e.Publishes == (reference.SubscriptionKey is null))))
                    throw new ArgumentException($"Operation {operation.Id} references an unknown or duplicate owner event declaration.");
            }
            Unique(module.Events.Select(e => $"{e.EventType}|{e.Publishes}|{e.SubscriptionKey}"), "event declaration");
            foreach (var declaration in module.Events)
                if (string.IsNullOrWhiteSpace(declaration.EventType) || (!declaration.Publishes && string.IsNullOrWhiteSpace(declaration.SubscriptionKey))
                    || (declaration.Publishes && declaration.SubscriptionKey is not null))
                    throw new ArgumentException("Invalid event surface declaration.");
        }
        Unique(definitions.SelectMany(m => m.ScheduledJobs).Select(j => j.Definition.Key), "scheduled job key");
        foreach (var module in definitions)
        foreach (var job in module.ScheduledJobs)
            if (job.Definition.Module != module.QualifiedKey)
                throw new ArgumentException("Scheduled job contribution must name its owning module.");
        Unique(definitions.SelectMany(m => m.CliRoots), "cross-module CLI root");
        foreach (var operation in definitions.SelectMany(m => m.Operations)) ValidatePermissions(operation.Permissions);
        var rows = (contributions ?? []).Select(FreezeSurface).ToArray();
        Unique(rows.Select(c => $"{c.Owner}|{c.Kind}|{c.Id}|{c.Channel}"), "surface contribution");
        foreach (var row in rows)
        {
            if (!byAssembly.TryGetValue(row.Owner, out var owner)) throw new ArgumentException("Unknown surface owner.");
            Required(row.Kind); Required(row.Id); Required(row.Name); Required(row.Channel);
            if (row.BindingVerified || row.CoverageLimit is not null || row.BusinessCapabilityId is not null || row.UiAction is not null)
                throw new ArgumentException("Static surface declarations cannot assert adapter verification or business capability identity.");
            ValidatePermissions(row.Permissions);
            if (row.Executable && ((row.OperationId is null && row.Origin != "transport") || string.IsNullOrWhiteSpace(row.Invocation)))
                throw new ArgumentException("Executable adapters require an operation and invocation.");
            if (row.OperationId is { } id && !owner.Operations.Any(o => o.Id == id))
                throw new ArgumentException("Adapter references an operation outside its owning module.");
        }
        surfaces = Copy(rows.OrderBy(c => c.Id, StringComparer.Ordinal));
        All = Copy(definitions);
        BusinessCapabilities = Copy(definitions.SelectMany(ProjectBusinessCapabilities)
            .OrderBy(c => c.Capability.Id.Value, StringComparer.Ordinal));
        Unique(BusinessCapabilities.Select(c => c.Capability.Id.Value), "business capability ID");
        byCapabilityId = BusinessCapabilities.ToFrozenDictionary(c => c.Capability.Id);

        void ValidatePermissions(IEnumerable<string> permissions)
        {
            Unique(permissions, "required permission");
            if (permissions.Any(p => !permissionIds.Contains(p))) throw new ArgumentException("Unknown required permission.");
        }
    }

    public ModuleDefinition Get(string key) => byKey.GetValueOrDefault(key) ?? byAssembly.GetValueOrDefault(key)
        ?? All.SingleOrDefault(m => m.Key == key) ?? throw new KeyNotFoundException("Module not found.");

    public BusinessCapabilityRegistration GetBusinessCapability(BusinessCapabilityId id) =>
        byCapabilityId.GetValueOrDefault(id) ?? throw new KeyNotFoundException("Business capability not found.");

    public ModuleSurfaceSnapshot Surface(string key)
    {
        var module = Get(key);
        return new(module, Copy(surfaces.Where(c => c.Owner == module.AssemblyName)));
    }

    public static ModuleSurfaceContribution FreezeSurface(ModuleSurfaceContribution surface) => surface with
    {
        Permissions = Copy(surface.Permissions), Resources = Copy(surface.Resources),
        RequestContracts = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            surface.RequestContracts.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal))
    };

    private static IEnumerable<BusinessCapabilityRegistration> ProjectBusinessCapabilities(ModuleDefinition module)
    {
        var localIds = module.BusinessCapabilities.Select(c => c.Id).ToHashSet();
        var linked = module.Operations.Where(o => o.BusinessCapabilityId is not null).ToLookup(o => o.BusinessCapabilityId!);
        foreach (var group in linked)
        foreach (var operation in group)
        {
            if (operation.IsInfrastructure)
                throw new ArgumentException($"Infrastructure operation {operation.Id} cannot reference a business capability.");
            if (!localIds.Contains(group.Key))
                throw new ArgumentException($"Operation {operation.Id} references a business capability not declared by {module.QualifiedKey}: {group.Key}.");
        }
        foreach (var capability in module.BusinessCapabilities)
        {
            // The prefix is a minting convention, not an ownership lookup: a published ID survives ownership moves.
            if (capability.Id?.Value is not { } value || !Regex.IsMatch(value, @"\A[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?:\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*)+\z"))
                throw new ArgumentException($"Invalid business capability ID on {module.QualifiedKey}.");
            Required(capability.Name); Required(capability.Description);
            if (!linked.Contains(capability.Id))
                throw new ArgumentException($"Business capability {capability.Id} must reference at least one operation in {module.QualifiedKey}.");
            yield return new(module.QualifiedKey, capability, Copy(linked[capability.Id].OrderBy(o => o.Id, StringComparer.Ordinal)));
        }
    }

    private static ModuleDefinition Freeze(ModuleDefinition module) => module with
    {
        BusinessCapabilities = Copy(module.BusinessCapabilities),
        Settings = Copy(module.Settings),
        ScheduledJobs = Copy(module.ScheduledJobs.Select(job => job with
        {
            Definition = job.Definition with
            {
                RequiredOperations = Copy(job.Definition.RequiredOperations),
                RequiredFeatures = Copy(job.Definition.RequiredFeatures)
            }
        })),
        Dependencies = Copy(module.Dependencies), CliRoots = Copy(module.CliRoots), Permissions = Copy(module.Permissions), Events = Copy(module.Events.Select(e => e with { EntityTypes = Copy(e.EntityTypes) })),
        Resources = Copy(module.Resources.Select(r => r with
        {
            RelatedResources = Copy(r.RelatedResources),
            Surfaces = Copy(r.Surfaces.Select(s => s with
            {
                Fields = s.Fields is { } fields ? Copy(fields) : null,
                RelatedResources = s.RelatedResources is { } related ? Copy(related) : null
            }))
        })),
        Projections = Copy(module.Projections.Select(p => p with { DerivedFrom = Copy(p.DerivedFrom), Surfaces = Copy(p.Surfaces) })),
        Operations = Copy(module.Operations.Select(o => o with
        {
            Permissions = Copy(o.Permissions), Parameters = Copy(o.Parameters), InterfaceExpectations = Copy(o.InterfaceExpectations),
            EventReferences = Copy(o.EventReferences)
        }))
    };
    private static IReadOnlyList<T> Copy<T>(IEnumerable<T> rows) => Array.AsReadOnly(rows.ToArray());
    private static void Key(string value)
    {
        if (!Regex.IsMatch(value, "^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$")) throw new ArgumentException("Invalid module or subsystem key.");
    }
    private static void Required(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Missing module metadata.");
    }
    private static void Unique(IEnumerable<string> values, string label)
    {
        var rows = values.ToArray();
        if (rows.Any(string.IsNullOrWhiteSpace) || rows.Distinct(StringComparer.Ordinal).Count() != rows.Length)
            throw new ArgumentException($"Invalid or duplicate {label}.");
    }
}
