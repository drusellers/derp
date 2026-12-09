using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.Abstractions.Resources;

/// <summary>Business meaning, independent of transport, volume and permitted operations.</summary>
[JsonConverter(typeof(DataClassJsonConverter))]
public enum DataClass { Configuration, Master, Transaction }

public sealed class DataClassJsonConverter() : JsonStringEnumConverter<DataClass>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Descriptive discovery only; never an authorization or document-state decision.</summary>
public sealed record BusinessResourceDefinition(
    string Id,
    string Owner,
    string Name,
    string Description,
    DataClass DataClass,
    string Identity,
    IReadOnlyList<string> RelatedResources,
    string Caveats,
    string? ParentResource = null)
{
    public IReadOnlyList<ResourceSurface> Surfaces { get; init; } = [];
}

/// <summary>An implemented entry point, not permission to execute it. UI invocations are navigation only.</summary>
public sealed record ResourceSurface(
    string ActionId,
    string Channel,
    string Effect,
    string AccessContext,
    string Invocation,
    string Notes,
    string? HttpMethod = null,
    string? Format = null,
    string? FormatVersion = null,
    IReadOnlyList<string>? Fields = null,
    IReadOnlyList<string>? RelatedResources = null);

/// <summary>Attached to real endpoint registrations; routes/methods come from API Explorer.</summary>
public sealed record ResourceEndpointMetadata(
    IReadOnlyList<string> ResourceIds,
    string ActionId,
    string Effect,
    string? ProjectionId = null,
    string? Format = null,
    string? Notes = null);

/// <summary>An inquiry has sources, not its own persisted-data classification.</summary>
public sealed record ResourceProjectionDefinition(
    string Id,
    string Name,
    IReadOnlyList<string> DerivedFrom,
    string Caveats)
{
    public string? Owner { get; init; }
    public IReadOnlyList<ResourceSurface> Surfaces { get; init; } = [];
}
