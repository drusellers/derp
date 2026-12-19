namespace DERP.Abstractions.Modules;

/// <summary>Code-owned module contributions. Registration describes capabilities; it grants no authority.</summary>
public interface IModule
{
    ModuleDefinition Definition { get; }
}

public sealed record SubsystemDefinition(string Key, string Name);

/// <summary>Stable short keys and assembly aliases are preserved; QualifiedKey disambiguates subsystem membership.</summary>
public sealed record ModuleDefinition(string Key, string AssemblyName, string Name, string Description,
    string Category, SubsystemDefinition? Subsystem = null)
{
    public string QualifiedKey => Subsystem is null ? Key : $"{Subsystem.Key}.{Key}";
    /// <summary>Declared semantic dependencies, not measured project-reference edges.</summary>
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    public IReadOnlyList<string> CliRoots { get; init; } = [];
    public IReadOnlyList<ModuleOperationDefinition> Operations { get; init; } = [];
    public IReadOnlyList<BusinessCapabilityDefinition> BusinessCapabilities { get; init; } = [];
    public IReadOnlyList<ModulePermissionDefinition> Permissions { get; init; } = [];
    public IReadOnlyList<ModuleSettingDefinition> Settings { get; init; } = [];
    public IReadOnlyList<ModuleEventDefinition> Events { get; init; } = [];
    public IReadOnlyList<DERP.Abstractions.Scheduling.ScheduledJobContribution> ScheduledJobs { get; init; } = [];
    public IReadOnlyList<DERP.Abstractions.Resources.BusinessResourceDefinition> Resources { get; init; } = [];
    public IReadOnlyList<DERP.Abstractions.Resources.ResourceProjectionDefinition> Projections { get; init; } = [];
    /// <summary>False until the owning module's complete public operation inventory has been reviewed.</summary>
    public bool PublicSurfaceReviewed { get; init; }
}

public enum ModuleSettingKind { Configuration, Record, Deployment }

/// <summary>Owner-reviewed documentation only. Defaults describe code behavior, never stored/runtime values or secrets.</summary>
public sealed record ModuleSettingDefinition(string Key, string Name, string Type, string Description,
    ModuleSettingKind Kind, string Scope, string Default, string Constraints, string Maintenance)
{
    public bool Sensitive { get; init; }
}

/// <summary>Stable identity in the business-capability namespace, distinct from any operation or resource ID.</summary>
public sealed record BusinessCapabilityId(string Value)
{
    public override string ToString() => Value;
}

/// <summary>Business intent declared by the owning module; not a dispatch or authorization contract.</summary>
public sealed record BusinessCapabilityDefinition(BusinessCapabilityId Id, string Name, string Description);

public enum ModuleOperationKind { Command, Query }

/// <summary>Application-service contract identity; never an executable delegate or permission grant.</summary>
public sealed record ModuleOperationDefinition(string Id, string Name, string Description,
    ModuleOperationKind Kind,
    [property: System.Text.Json.Serialization.JsonIgnore] Type RequestType,
    [property: System.Text.Json.Serialization.JsonIgnore] Type ResultType, IReadOnlyList<string> Permissions)
{
    public string RequestContract => ServiceMethod ?? RequestType.FullName ?? RequestType.Name;
    public string ResultContract => ResultType.FullName ?? ResultType.Name;
    public string? ServiceMethod { get; init; }
    /// <summary>An explicit reference to a capability declared by this operation's module.</summary>
    public BusinessCapabilityId? BusinessCapabilityId { get; init; }
    /// <summary>Deliberately outside business capabilities. False with no capability ID means unadopted.</summary>
    public bool IsInfrastructure { get; init; }
    public IReadOnlyList<ModuleInterfaceExpectation> InterfaceExpectations { get; init; } = [];
    public IReadOnlyList<ModuleOperationEventReference> EventReferences { get; init; } = [];
    public IReadOnlyList<ModuleParameterDefinition> Parameters { get; init; } = [];
    public string AuthorizationNotes { get; init; } = "Execution requires the declared host/service trust context and applicable resource authorization. Empty static prerequisites never grant permission or prove host availability.";
}

public sealed record ModuleParameterDefinition(string Name,
    [property: System.Text.Json.Serialization.JsonIgnore] Type Type, bool Required)
{
    public string Contract => Type.FullName ?? Type.Name;
}

public sealed record ModulePermissionDefinition(string Id, string Description, string? AuthorizationOperation = null);

/// <summary>Durable event details are contributed by Event Management; module discovery retains their identities.</summary>
public sealed record ModuleEventDefinition(string EventType, bool Publishes, string? SubscriptionKey = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public Type? PayloadType { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public Type? HandlerType { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public DERP.Abstractions.Events.EventConsumerInvoker? Invoke { get; init; }
    public string? PayloadContract => PayloadType?.FullName;
    public string? HandlerContract => HandlerType?.FullName;
    public string? DisplayName { get; init; }
    public string? Description { get; init; }
    public DERP.Abstractions.Events.EventClassification Classification { get; init; } = DERP.Abstractions.Events.EventClassification.Integration;
    public DERP.Abstractions.Events.EventContractStatus Status { get; init; } = DERP.Abstractions.Events.EventContractStatus.Active;
    public string? SubjectType { get; init; }
    public IReadOnlyList<string> EntityTypes { get; init; } = [];
    public int MaxAttempts { get; init; } = 5;
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromSeconds(60);
}

/// <summary>Attached to a real transport adapter; discovery obtains invocation details from that adapter.</summary>
public sealed record ModuleOperationAdapterMetadata(string Owner, string OperationId)
{
    /// <summary>Describes a real limitation if this adapter only supports part of the operation contract.</summary>
    public string? CoverageLimit { get; init; }
}

public sealed record ModuleUiActionReference(string Page, string Field, string Value);

public sealed record ModuleSurfaceContribution(string Owner, string Kind, string Id, string Name,
    string Channel, string? Invocation, bool Executable, IReadOnlyList<string> Permissions,
    string? OperationId = null)
{
    /// <summary>Transport means an actual registered endpoint, command, form action or tool, never a generic dispatcher.</summary>
    public string Origin { get; init; } = "programmatic";
    public string Effect { get; init; } = "unknown";
    /// <summary>Explicit binding found on a live adapter registration; does not test business behavior.</summary>
    public bool BindingVerified { get; init; }
    public string? CoverageLimit { get; init; }
    public BusinessCapabilityId? BusinessCapabilityId { get; init; }
    public ModuleUiActionReference? UiAction { get; init; }
    public IReadOnlyList<string> Resources { get; init; } = [];
    public IReadOnlyDictionary<string, string> RequestContracts { get; init; } = new Dictionary<string, string>();
}

public sealed record ModuleSurfaceSnapshot(ModuleDefinition Module, IReadOnlyList<ModuleSurfaceContribution> Surfaces)
{
    public IReadOnlyList<string> UnavailableChannels { get; init; } = [];
    public ModuleInterfaceCoverage? InterfaceCoverage { get; init; }
    public CapabilityReference? CapabilityReference { get; init; }
}

/// <summary>Projects an existing host registry; must authorize inspection and never execute capabilities.</summary>
public interface IModuleSurfaceProvider
{
    Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default);
}

public sealed record ModuleSurfaceSet(IReadOnlyList<ModuleSurfaceContribution> Surfaces,
    IReadOnlyList<string> UnavailableChannels)
{
    public IReadOnlyList<ModuleInterface> AssessedInterfaces { get; init; } = [];
}

/// <summary>Composition roots are not business modules, but can appear in the documentation inventory.</summary>
public sealed record ApplicationDefinition(string Key, string AssemblyName, string Description);
