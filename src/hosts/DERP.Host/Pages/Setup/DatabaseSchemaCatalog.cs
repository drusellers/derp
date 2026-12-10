using Npgsql;

namespace DERP.Web.Pages.Setup;

public sealed record DatabaseSchema(string Name, int Tables, int Views);
public interface IDatabaseSchemaQuery
{
    Task<IReadOnlyList<DatabaseSchema>> Read(CancellationToken ct);
}

/// <summary>Reads PostgreSQL metadata only; never reads company rows or changes the database.</summary>
public sealed class DatabaseSchemaQuery(NpgsqlDataSource source) : IDatabaseSchemaQuery
{
    public async Task<IReadOnlyList<DatabaseSchema>> Read(CancellationToken ct)
    {
        await using var command = source.CreateCommand("""
            SELECT n.nspname,
                count(c.oid) FILTER (WHERE c.relkind IN ('r', 'p'))::int,
                count(c.oid) FILTER (WHERE c.relkind IN ('v', 'm'))::int
            FROM pg_catalog.pg_namespace n
            LEFT JOIN pg_catalog.pg_class c ON c.relnamespace = n.oid
            WHERE left(n.nspname, 3) <> 'pg_' AND n.nspname <> 'information_schema'
            GROUP BY n.nspname
            ORDER BY n.nspname
            """);
        command.CommandTimeout = 5;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var schemas = new List<DatabaseSchema>();
        while (await reader.ReadAsync(ct))
            schemas.Add(new(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)));
        return schemas;
    }
}

public static class DatabaseSchemaCatalog
{
    public sealed record Definition(string Name, string Group, string Purpose);
    public sealed record Entry(DatabaseSchema Schema, string Purpose);
    public sealed record Group(string Key, string Title, string Description, IReadOnlyList<Entry> Schemas);

    // Documentation categories describe ownership, not permissions or separate databases.
    public static IReadOnlyList<Definition> Definitions { get; } = Array.AsReadOnly<Definition>([
        new("system", "platform", "Database bootstrap, extensions and migration infrastructure"),
        new("IAM", "platform", "Users and identities; the schema name is case-sensitive"),
        new("configuration", "platform", "Database-backed application and module settings"),
        new("events", "platform", "Transactional events, subscriptions, leased delivery and receipts"),
        new("scheduling", "platform", "Administrator schedules and durable execution evidence"),
        new("runtime", "platform", "Process-lifetime runtime identities and heartbeats"),
        new("quartz", "infrastructure", "Quartz-managed operational scheduler state; deployed explicitly, never administered as business data"),
        new("ui", "platform", "Screen layouts, role overrides and workspace navigation"),
        new("llm", "platform", "AI providers, models, profiles and approvals"),
        new("customers", "business", "Shared customer master and addresses"),
        new("vendors", "business", "Shared vendor master"),
        new("inventory", "business", "Item master, units and stocking definitions"),
        new("sales", "business", "Sales orders, approvals and commercial shipment results"),
        new("purchasing", "business", "Purchase orders, supplier pricing and goods-receipt results"),
        new("gl", "business", "Chart of accounts, journals and accounting periods"),
        new("receivables", "business", "Customer invoices, receipts and applications"),
        new("payables", "business", "Vendor invoices, payments and applications"),
        new("payment_terms", "business", "Shared billing terms and credit policy"),
        new("warehouse", "business", "Facilities, bins and physical allocation grants"),
        new("stock", "business", "Immutable physical movements and on-hand quantities"),
        new("wms", "business", "Warehouse work, confirmations, cartons and dispatch"),
        new("planning", "business", "Planning proposals and advisory notices"),
        new("functional_design", "supporting", "Reviewed setup decisions and application evidence"),
        new("onboarding", "supporting", "Company binding, setup tasks and verification"),
        new("edi", "supporting", "Trading partners and ERP integration enrollment"),
        new("reporting", "read-models", "Cross-module reporting read models"),
        new("analytics", "read-models", "Cross-module analytical read models"),
        new("public", "infrastructure", "PostgreSQL default namespace and extension objects")
    ]);

    public static IReadOnlyList<Group> Categorize(IReadOnlyList<DatabaseSchema> schemas)
    {
        var definitions = Definitions.ToDictionary(d => d.Name, StringComparer.Ordinal);
        var entries = schemas.Select(schema => (
            Group: definitions.GetValueOrDefault(schema.Name)?.Group ?? "infrastructure",
            Entry: new Entry(schema, definitions.GetValueOrDefault(schema.Name)?.Purpose
                ?? "Additional or extension-owned namespace; no DERP ownership category declared"))).ToArray();
        return new Group[]
        {
            new("platform", "Platform schemas", "Shared technical capabilities and durable infrastructure.", []),
            new("business", "Business schemas", "Domain-owned masters, configuration, transactions and ledgers.", []),
            new("supporting", "Setup and integration schemas", "Company setup evidence and external-system integration.", []),
            new("read-models", "Cross-module read models", "Dedicated reporting and analytics namespaces, when present. Operational inquiries can also read domain-owned schemas.", []),
            new("infrastructure", "PostgreSQL and other schemas", "Default, extension-owned and uncategorized namespaces. PostgreSQL internal schemas are omitted.", [])
        }.Select(group => group with
        {
            Schemas = entries.Where(e => e.Group == group.Key).Select(e => e.Entry)
                .OrderBy(e => e.Schema.Name, StringComparer.Ordinal).ToArray()
        }).ToArray();
    }
}
