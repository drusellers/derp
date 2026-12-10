using System.Net;
using DERP.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Customer_collection_role_layout_saves_hides_resets_and_keeps_roles_separate()
    {
        const string list = "/master-data/customers";
        const string editor = "/ui/screens/customers.list/layout";
        var html = await Get(list);
        Assert.That(html, Does.Contain("Configurable view · Role layout").And.Contain("data-widget-key=\"customers.list-results\"")
            .And.Contain(editor).And.Contain("Edit role layout"));
        html = await Get(editor);
        Assert.That(html, Does.Contain("Customer results").And.Not.Contain("Customer details"));
        var fields = EditorForm(html);
        Assert.That(fields["Input.RoleKey"], Is.EqualTo("sales"));
        using (var noToken = await client.PostAsync(editor, new FormUrlEncodedContent(new Dictionary<string, string>())))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        fields["Input.Rows[0].IsVisible"] = "false";
        fields["Input.Rows[0].ColumnSpan"] = "6";
        using (var saved = await EditorPost(editor, fields))
            Assert.That(await AssertRedirect(saved), Is.EqualTo(list));
        html = await Get(list);
        Assert.That(html, Does.Contain("Configurable view · Role layout").And.Contain("Search and filters").And.Contain("New customer")
            .And.Not.Contain("data-widget-key=\"customers.list-results\"").And.Not.Contain("Records on this page:"));
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=accounting");
        try { Assert.That(await Get(list), Does.Contain("data-widget-key=\"customers.list-results\"")); }
        finally { client.DefaultRequestHeaders.Remove("Cookie"); }
        using (var stale = await EditorPost(editor, fields))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var current = EditorForm(await Get(editor));
        using (var reset = await EditorPost(editor, current, "Reset"))
            Assert.That(await AssertRedirect(reset), Is.EqualTo(list));
        Assert.That(await Get(list), Does.Contain("data-widget-key=\"customers.list-results\""));
        var registry = await Get("/ui/screens/customers.list");
        Assert.That(WebUtility.HtmlDecode(registry), Does.Contain("Configurable · Role layout").And.Contain("Edit collection role layout")
            .And.Not.Contain("Choose a record"));
        using var unknown = await client.GetAsync("/ui/screens/unknown.list/layout");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Customer_collection_layout_rejects_invalid_geometry_context_and_role_changes()
    {
        const string editor = "/ui/screens/customers.list/layout";
        var fields = EditorForm(await Get(editor));
        fields["Input.Rows[0].ColumnSpan"] = "6";
        fields["Input.Rows[0].ColumnStart"] = "12";
        using (var invalid = await EditorPost(editor, fields))
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Invalid widget grid coordinates"));
        fields["Input.Rows[0].ColumnStart"] = "1";
        fields["Input.Rows[0].WidgetKey"] = "sales.customer-details";
        using (var invalid = await EditorPost(editor, fields))
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Remove unsupported placements"));
        fields = EditorForm(await Get(editor));
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=accounting");
        try
        {
            using var changedRole = await EditorPost(editor, fields);
            Assert.That(changedRole.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        }
        finally { client.DefaultRequestHeaders.Remove("Cookie"); }
    }

    private sealed class CollectionLayoutReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(operation != "ManageScreenLayouts");
    }
    [Test]
    public async Task Customer_collection_layout_editor_and_gear_require_manage_permission()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, CollectionLayoutReader>();
        }));
        using var reader = host.CreateClient();
        var html = await reader.GetStringAsync("/master-data/customers");
        Assert.That(html, Does.Contain("Configurable view · Role layout").And.Not.Contain("Edit role layout"));
        using var denied = await reader.GetAsync("/ui/screens/customers.list/layout");
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
