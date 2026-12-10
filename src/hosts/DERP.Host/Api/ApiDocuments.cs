namespace DERP.Web.Api;

public sealed record ApiDocument<TData>(TData Data, ApiMeta Meta, IReadOnlyDictionary<string, ApiLink>? Links = null)
{
    public static ApiDocument<TData> Create(TData data, IReadOnlyDictionary<string, ApiLink>? links = null) =>
        new(data, ApiMeta.Current, links);
}

public sealed record ApiMeta(string SchemaVersion)
{
    public static ApiMeta Current { get; } = new("0.1");
}

public sealed record ApiLink(string Href, string Method = "GET");

public sealed record ApiRoot(string Name, string Description, IReadOnlyList<string> Capabilities);

public sealed record ApiStatus(string Status, string Environment, ApiDatabaseStatus Database);

public sealed record ApiDatabaseStatus(string Provider, bool ConnectionStringConfigured);

public sealed record ApiSchema(string Version, ApiEnvelopeSchema Envelope, IReadOnlyList<ApiResourceSchema> Resources);

public sealed record ApiEnvelopeSchema(
    string DataProperty,
    string MetaProperty,
    string LinksProperty,
    string ErrorProperty,
    string PropertyNamingPolicy);

public sealed record ApiResourceSchema(string Name, string Path, string Description);

public sealed record ApiBusinessResourceCatalog(
    string CatalogVersion,
    string Coverage,
    string Caveats,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<DERP.Abstractions.Resources.BusinessResourceDefinition> Resources,
    IReadOnlyList<DERP.Abstractions.Resources.ResourceProjectionDefinition> Projections);
