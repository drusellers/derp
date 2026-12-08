using System.Net;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("vendors", "purchasing.vendors.detail", "purchasing.vendor-details", "Vendor")]
    [TestCase("items", "inventory.items.detail", "inventory.item-details", "Item")]
    [TestCase("warehouses", "warehouse.warehouses.detail", "warehouse.warehouse-details", "Warehouse")]
    public async Task Master_record_screens_compose_and_share_visual_role_editor_without_changing_business_records(
        string kind, string key, string widget, string label)
    {
        var created = await Master(kind, null, "Record rollout " + label);
        var id = WarehousePathId(created);
        var record = kind == "warehouses" ? $"/warehouse/warehouses/{id}" : $"/master-data/{kind}/{id}";
        var html = await Get(record);
        Assert.That(html, Does.Contain("data-screen-template=\"master\"").And.Contain($"data-widget-key=\"{widget}\"")
            .And.Contain("Edit role layout").And.Contain("Record rollout " + label).And.Contain($"href=\"{record}/edit\""));
        Assert.That(await Get(record + "/edit"), Does.Contain("Save " + label.ToLowerInvariant()));
        using (var rejected = await client.PostAsync(record, new FormUrlEncodedContent(new Dictionary<string, string>())))
            Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        var editor = $"/ui/screens/{key}/records/{id}/layout";
        Assert.That(html, Does.Contain(editor));
        html = await Get(editor);
        Assert.That(html, Does.Contain("Edit " + label.ToLowerInvariant() + " layout").And.Contain("data-layout-canvas").And.Contain("Region map"));
        var form = EditorForm(html);
        form["Input.Rows[0].RegionKey"] = "aside";
        form["Input.Rows[0].ColumnSpan"] = "6";
        using (var save = await EditorPost(editor, form))
        {
            Assert.That(save.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await save.Content.ReadAsStringAsync());
            Assert.That(save.Headers.Location!.OriginalString, Is.EqualTo(record));
        }
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var binding = await store.GetRoleOverride(key, "sales", default);
        var saved = await store.Get(binding.LayoutId!.Value, default);
        Assert.That(saved.ScreenKey, Is.EqualTo(key));
        Assert.That(saved.Placements.Single(p => p.WidgetKey == widget).WidgetKey, Is.EqualTo(widget));
        Assert.That(saved.Placements.Single(p => p.WidgetKey == widget).RegionKey, Is.EqualTo("aside"));
        Assert.That(saved.Placements.Single(p => p.WidgetKey == widget).ColumnSpan, Is.EqualTo(6));
        Assert.That((await store.GetRoleOverride("sales.customers.detail", "sales", default)).LayoutId, Is.Null);
        Assert.That(await Get(record), Does.Contain("Record rollout " + label).And.Contain("span 6"));
        Assert.That(await Get($"/ui/screens/{key}?Layout={saved.Id}"), Does.Contain("Saved widget placements").And.Contain(widget));
        var editAgain = EditorForm(await Get(editor));
        using (var reset = await EditorPost(editor, new() {
            ["Input.RoleKey"] = "sales", ["Input.AssignmentVersion"] = editAgain["Input.AssignmentVersion"],
            ["__RequestVerificationToken"] = editAgain["__RequestVerificationToken"] }, "Reset"))
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await store.GetRoleOverride(key, "sales", default)).LayoutId, Is.Null);
    }

    [Test]
    public async Task Screen_catalog_tracks_defaults_assignments_clears_and_rejects_cross_screen_widgets()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        var widget = LayoutPlacement("sales.customer-details");
        await SaveLayout(first, LayoutRequest("<script>Catalog name</script>", widget));
        await SaveLayout(second, LayoutRequest("Role-only catalog template", widget with { Id = Guid.NewGuid() }) with { IsDefault = false });
        var binding = await BindRole(second, role: "sales");
        var html = await Get("/ui/screens/sales.customers.detail");
        Assert.That(html, Does.Contain("&lt;script&gt;Catalog name&lt;/script&gt;").And.Not.Contain("<script>Catalog name</script>")
            .And.Contain("Role-only catalog template").And.Contain(binding.Version!.Value.ToString()));
        var state = await store.ReadManagementSnapshot(["sales.customers.detail"], default);
        Assert.That(state.Screens.Single().LayoutCount, Is.EqualTo(2));
        Assert.That(state.Screens.Single().DefaultLayoutId, Is.EqualTo(first));
        Assert.That(state.Roles.Single(r => r.RoleKey == "sales").LayoutId, Is.EqualTo(second));
        await BindRole(null, binding.Version, role: "sales");
        state = await store.ReadManagementSnapshot(["sales.customers.detail"], default);
        Assert.That(state.Roles.Single(r => r.RoleKey == "sales").LayoutId, Is.Null);
        using (var otherScreen = await client.GetAsync("/ui/screens/inventory.items.detail?Layout=" + first))
            Assert.That(otherScreen.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var catalog = scope.ServiceProvider.GetRequiredService<DERP.UserInterfaceManagement.IScreenLayoutValidator>();
        Assert.Throws<ArgumentException>(() => catalog.Normalize("inventory.items.detail", [widget]));
        Assert.ThrowsAsync<ArgumentException>(async () => await store.ReadManagementSnapshot(Enumerable.Range(0, 65).Select(i => "screen" + i).ToArray(), default));
    }

    private sealed class ScreenRegistryReadOnly : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation == "ReadScreenLayouts");
    }
    [Test]
    public async Task Screen_management_is_read_only_bounded_metadata_and_does_not_require_business_or_manage_permissions()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ScreenRegistryReadOnly>();
        }));
        using var reader = host.CreateClient();
        var html = await reader.GetStringAsync("/ui/screens/sales.customers.detail");
        Assert.That(html, Does.Contain("Screen Management").And.Contain("sales.customers.detail")
            .And.Contain("ReadCustomerFinancialSettings").And.Contain("customer-open-orders").And.Contain("Role assignments")
            .And.Not.Contain("Save Sales layout").And.Not.Contain("v@widget.ConfigurationVersion"));
        using (var invalid = await reader.GetAsync("/ui/screens?screen=unknown")) Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var invalidPage = await reader.GetAsync("/ui/screens?PageNumber=0")) Assert.That(invalidPage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await LayoutToken(reader);
        using (var post = await reader.PostAsync("/ui/screens", new FormUrlEncodedContent(new Dictionary<string, string>())))
            Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        await using var deniedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyCustomer>();
        }));
        using var denied = deniedHost.CreateClient();
        using var response = await denied.GetAsync("/ui/screens");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        foreach (var key in new[] { "sales.customers.detail", "pages.masterdata.customers.index" })
        {
            using var detail = await denied.GetAsync("/ui/screens/" + key);
            Assert.That(detail.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }

    [TestCase("vendors", "purchasing.vendors.detail")]
    [TestCase("items", "inventory.items.detail")]
    [TestCase("warehouses", "warehouse.warehouses.detail")]
    public async Task Master_record_and_layout_reads_authorize_entity_before_queries(string kind, string screen)
    {
        var id = WarehousePathId(await Master(kind, null, "Denied record"));
        var route = kind == "warehouses" ? $"/warehouse/warehouses/{id}" : $"/master-data/{kind}/{id}";
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => {
            s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ScreenRegistryReadOnly>();
        }));
        using var reader = host.CreateClient();
        using var record = await reader.GetAsync(route);
        Assert.That(record.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var editor = await reader.GetAsync($"/ui/screens/{screen}/records/{id}/layout");
        Assert.That(editor.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var missing = await client.GetAsync(route.Replace(id.ToString(), Guid.NewGuid().ToString()));
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
