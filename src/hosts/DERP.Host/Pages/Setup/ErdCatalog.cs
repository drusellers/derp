using System.Text;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DERP.Web.Pages.Setup;

/// <summary>Design-time EF mappings only: never opens a connection or reads company data.</summary>
public static class ErdCatalog
{
    public sealed record Column(string Name, string Type, bool Nullable, bool PrimaryKey, bool ForeignKey);
    public sealed record Table(string Id, string Assembly, string Name, string Color, IReadOnlyList<Column> Columns);
    public sealed record Relationship(string From, string To, string Columns, bool Optional = false, bool Unique = false, bool Identifying = false);
    public sealed record Diagram(IReadOnlyList<Table> Tables, IReadOnlyList<Relationship> Relationships);
    private static readonly Lazy<Diagram> Cached = new(Build);
    public static Diagram Current => Cached.Value;

    private static Diagram Build()
    {
        var tables = new List<Table>();
        var relationships = new List<Relationship>();
        Add<DERP.Customers.CustomersDbContext>("sales", o => new(o));
        Add<DERP.Vendors.VendorsDbContext>("purchasing", o => new(o));
        Add<DERP.Inventory.InventoryDbContext>("warehouse", o => new(o));
        Add<DERP.Warehouse.WarehouseDbContext>("warehouse", o => new(o));
        Add<DERP.WarehouseManagement.WarehouseManagementDbContext>("warehouse", o => new(o));
        Add<DERP.Stock.StockDbContext>("warehouse", o => new(o));
        Add<DERP.Sales.SalesDbContext>("sales", o => new(o));
        Add<DERP.Receivables.ReceivablesDbContext>("receivables", o => new(o));
        Add<DERP.Purchasing.PurchasingDbContext>("purchasing", o => new(o));
        Add<DERP.Payables.PayablesDbContext>("payables", o => new(o));
        Add<DERP.GL.GlDbContext>("accounting", o => new(o));
        Add<DERP.Planning.PlanningDbContext>("planning", o => new(o));
        Add<DERP.EventManagement.EventDbContext>("setup", o => new(o));
        Add<DERP.Configuration.ConfigurationDbContext>("setup", o => new(o));
        Add<DERP.FunctionalDesign.FunctionalDesignDbContext>("setup", o => new(o));
        Add<DERP.Llm.LlmDbContext>("setup", o => new(o));
        var names = tables.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        return new(tables.OrderBy(t => t.Assembly).ThenBy(t => t.Name).ToArray(),
            relationships.Where(r => names.Contains(r.From) && names.Contains(r.To)).Distinct()
                .OrderBy(r => r.From).ThenBy(r => r.To).ThenBy(r => r.Columns).ToArray());

        void Add<T>(string role, Func<DbContextOptions<T>, T> create) where T : DbContext
        {
            // A syntactically valid placeholder is enough for model construction; no server is contacted.
            var options = new DbContextOptionsBuilder<T>().UseDerpDatabase(new DerpDataOptions
                { ConnectionString = "Host=localhost;Database=erd_metadata" }).Options;
            using var context = create(options);
            var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
            foreach (var table in model.Tables.Where(t => !t.IsExcludedFromMigrations))
            {
                var name = $"{table.Schema}.{table.Name}";
                var foreignColumns = table.ForeignKeyConstraints.SelectMany(f => f.Columns).ToHashSet();
                tables.Add(new($"t{tables.Count}", typeof(T).Assembly.GetName().Name!, name, ErpRoles.Get(role).Color,
                    table.Columns.Select(c => new Column(c.Name, c.StoreType, c.IsNullable,
                        table.PrimaryKey?.Columns.Contains(c) == true, foreignColumns.Contains(c))).ToArray()));
                foreach (var fk in table.ForeignKeyConstraints)
                    relationships.Add(new(name, $"{fk.PrincipalTable.Schema}.{fk.PrincipalTable.Name}",
                        string.Join(", ", fk.Columns.Select(c => c.Name)),
                        fk.Columns.Any(c => c.IsNullable), fk.MappedForeignKeys.All(f => f.IsUnique),
                        fk.Columns.All(c => table.PrimaryKey?.Columns.Contains(c) == true)));
            }
        }
    }

    public static string ToMermaid(Diagram diagram, bool includeColumns = true)
    {
        var source = new StringBuilder("erDiagram\n    direction LR\n");
        var groups = diagram.Tables.GroupBy(t => t.Assembly).ToArray();
        for (var i = 0; i < groups.Length; i++)
        {
            source.AppendLine($"subgraph assembly{i}[\"{Escape(groups[i].Key)}\"]");
            foreach (var table in groups[i])
            {
                // Assembly subgraphs provide context; retain qualified names only for identity/links.
                var label = table.Name[(table.Name.IndexOf('.') + 1)..];
                source.AppendLine($"{table.Id}[\"{Escape(label)}\"]" + (includeColumns ? " {" : ""));
                if (!includeColumns) continue;
                foreach (var column in table.Columns)
                {
                    // Mermaid attribute types cannot contain whitespace; detail pages retain exact SQL types.
                    var type = column.Type.Replace(" ", "_") + (column.Nullable ? "?" : "");
                    var keys = column.PrimaryKey && column.ForeignKey ? " PK, FK"
                        : column.PrimaryKey ? " PK" : column.ForeignKey ? " FK" : "";
                    source.AppendLine($"    {type} {column.Name}{keys}");
                }
                source.AppendLine("}");
            }
            source.AppendLine("end");
            source.AppendLine($"classDef assemblyColor{i} stroke:{groups[i].First().Color},stroke-width:2px");
            source.AppendLine($"class {string.Join(',', groups[i].Select(t => t.Id))} assemblyColor{i}");
        }
        var ids = diagram.Tables.ToDictionary(t => t.Name, t => t.Id);
        foreach (var r in diagram.Relationships)
        {
            // Child -> parent: a child has zero/one or exactly one parent; a parent has
            // zero/many children, or zero/one when the FK is unique. No minimum child is implied.
            var child = r.Unique ? "|o" : "}o";
            var parent = r.Optional ? "o|" : "||";
            var line = r.Identifying ? "--" : "..";
            source.AppendLine($"{ids[r.From]} {child}{line}{parent} {ids[r.To]} : \"{(includeColumns ? Escape(r.Columns) : "references")}\"");
        }
        return source.ToString();
    }

    private static string Escape(string value) => value.Replace("&", "&amp;").Replace("\"", "&quot;");
}
