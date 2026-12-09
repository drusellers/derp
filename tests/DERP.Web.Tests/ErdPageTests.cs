using System.Net;
using DERP.Abstractions;
using DERP.Web.Pages.Setup;

namespace DERP.Web.Tests;

public sealed class ErdPageTests
{
    [Test]
    public void Catalog_uses_owned_tables_and_declared_cross_assembly_foreign_keys()
    {
        var diagram = ErdCatalog.Current;
        Assert.That(diagram.Tables.Select(t => t.Name), Is.Unique);
        Assert.That(diagram.Tables.Single(t => t.Name == "customers.customers").Assembly, Is.EqualTo("DERP.Customers"));
        Assert.That(diagram.Tables.Single(t => t.Name == "sales.sales_orders").Color, Is.EqualTo(ErpRoles.Get("sales").Color));
        Assert.That(diagram.Relationships.Any(r => r.From.StartsWith("sales.") && r.To == "customers.customers"), Is.True);
        Assert.That(diagram.Tables.All(t => t.Columns.Count > 0), Is.True);
        var source = ErdCatalog.ToMermaid(diagram);
        Assert.That(source, Does.StartWith("erDiagram").And.Contain("subgraph assembly").And.Contain("stroke:#2563eb"));
        Assert.That(source.Split("subgraph ").Length - 1, Is.EqualTo(diagram.Tables.Select(t => t.Assembly).Distinct().Count()));
    }

    [Test]
    public void Mermaid_uses_native_attribute_rows_and_schema_derived_cardinalities()
    {
        var diagram = new ErdCatalog.Diagram(
            [
                new("t0", "DERP.Test", "test.parent", "#2563eb", [new("id", "uuid", false, true, false)]),
                new("t1", "DERP.Test", "test.child", "#2563eb",
                    [new("parent_id", "uuid", false, true, true), new("amount", "numeric(19,4)", true, false, false)])
            ],
            [
                new("test.child", "test.parent", "required_parent"),
                new("test.child", "test.parent", "optional_unique_parent", Optional: true, Unique: true),
                new("test.child", "test.parent", "identifying_parent", Identifying: true)
            ]);
        var source = ErdCatalog.ToMermaid(diagram);
        Assert.That(source, Does.Contain("uuid parent_id PK, FK").And.Contain("numeric(19,4)? amount")
            .And.Contain("t1 }o..|| t0").And.Contain("t1 |o..o| t0").And.Contain("t1 }o--|| t0"));
        Assert.That(source, Does.Not.Contain("<br/>").And.Not.Contain("flowchart"));
        var overview = ErdCatalog.ToMermaid(diagram, includeColumns: false);
        Assert.That(source, Does.Contain("t1[\"child\"]").And.Not.Contain("test.child"));
        Assert.That(overview, Does.Contain("t1[\"child\"]").And.Not.Contain("test.child").And.Contain("subgraph assembly")
            .And.Not.Contain("uuid parent_id").And.Not.Contain("numeric(19,4)"));
    }

    [Test]
    public async Task Table_directory_search_and_definitions_are_read_only_and_linked()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var list = await client.GetStringAsync("/documentation/database/erd/tables?q=CUSTOMERS");
        Assert.That(list, Does.Contain("/documentation/database/erd/tables/customers.customers")
            .And.Not.Contain("/documentation/database/erd/tables/sales.sales_orders"));
        Assert.That(await client.GetStringAsync("/documentation/database/erd/tables?q=not-a-table"),
            Does.Contain("No tables match your search."));
        var html = await client.GetStringAsync("/documentation/database/erd/tables/customers.customers");
        Assert.That(html, Does.Contain("<h1>customers.customers</h1>")
            .And.Contain("Column definitions").And.Contain("customer_number")
            .And.Contain("Referenced by other tables").And.Contain("/documentation/database/erd/tables/sales.sales_orders")
            .And.Contain("aria-current=\"location\""));
        Assert.That((await client.GetAsync("/documentation/database/erd/tables/unknown.table")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Page_is_read_only_navigable_and_has_no_javascript_fallbacks()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var html = await client.GetStringAsync("/documentation/database/erd");
        Assert.That(html, Does.Contain("<h1>ERD</h1>").And.Contain("Overview shows table names only")
            .And.Contain("erd-source").And.Contain("/dist/erd.js").And.Contain("aria-current=\"location\""));
        var filtered = await client.GetStringAsync("/documentation/database/erd/DERP.Customers");
        Assert.That(filtered, Does.Contain("/documentation/database/erd/tables/customers.customers").And.Not.Contain("/documentation/database/erd/tables/sales.sales_orders"));
        Assert.That(filtered, Does.Contain("uuid id PK").And.Contain("Table definitions (all columns)"));
        Assert.That(html, Does.Contain("/documentation/database/erd/DERP.Customers").And.Not.Contain("uuid id PK"));
        Assert.That((await client.GetAsync("/documentation/database/erd/unknown")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
