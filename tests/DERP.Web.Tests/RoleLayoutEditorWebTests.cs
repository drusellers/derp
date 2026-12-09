using DERP.Web.Widgets.Customers;
using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static Dictionary<string, string> EditorForm(string html)
    {
        var form = Regex.Match(html, "<form\\b(?=[^>]*class=\"layout-editor\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;
        Assert.That(form, Is.Not.Empty);
        var fields = new Dictionary<string, string>();
        foreach (Match tag in Regex.Matches(form, "<input\\b[^>]*>"))
        {
            string Attribute(string key) => WebUtility.HtmlDecode(Regex.Match(tag.Value, "\\b" + key + "=\"([^\"]*)\"").Groups[1].Value);
            var name = Attribute("name");
            if (name == "" || Attribute("type") == "checkbox" && !tag.Value.Contains("checked=")) continue;
            fields.TryAdd(name, Attribute("value")); // Checked true precedes the generated hidden false.
        }
        foreach (Match select in Regex.Matches(form, "<select\\b[^>]*>.*?</select>", RegexOptions.Singleline))
        {
            var name = WebUtility.HtmlDecode(Regex.Match(select.Value, "\\bname=\"([^\"]+)\"").Groups[1].Value);
            var option = Regex.Match(select.Value, "<option\\b(?=[^>]*selected=)[^>]*>");
            if (!option.Success) option = Regex.Match(select.Value, "<option\\b[^>]*>");
            if (name != "" && option.Success)
                fields.TryAdd(name, WebUtility.HtmlDecode(Regex.Match(option.Value, "\\bvalue=\"([^\"]*)\"").Groups[1].Value));
        }
        return fields;
    }
    private async Task<HttpResponseMessage> EditorPost(string path, Dictionary<string, string> fields, string? handler = null) =>
        await client.PostAsync(path + (handler is null ? "" : "?handler=" + handler), new FormUrlEncodedContent(fields));
    private static SaveRoleLayoutEdit Draft(RoleLayoutEditState state, params PlacementWrite[] placements) =>
        new(state.Binding.Version, state.Layout?.Id, state.Layout?.Version, placements);

    [Test]
    public async Task Layout_editor_native_forms_add_move_resize_options_save_copy_and_reset_without_changing_shared_layout()
    {
        var customer = CustomerTabPath(await Master("customers", null, "Layout editor customer"));
        var sharedId = Guid.NewGuid();
        var shared = await SaveLayout(sharedId, LayoutRequest("Shared", LayoutPlacement("sales.customer-details"), LayoutPlacement("receivables.customer-terms", 100)));
        await BindRole(sharedId, role: "sales"); await BindRole(sharedId);
        var path = customer + "/detail/layout";
        var html = await client.GetStringAsync(path);
        Assert.That(html, Does.Contain("Edit customer layout").And.Contain("Work as Sales").And.Contain("Role override"));
        var form = EditorForm(html);
        form["NewWidgetKey"] = "sales.customer-open-orders"; form["change"] = "add";
        using (var added = await EditorPost(path, form, "Change"))
        {
            Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            html = await added.Content.ReadAsStringAsync();
        }
        Assert.That(html, Does.Contain("data-editor-widget=\"sales.customer-open-orders\""));
        form = EditorForm(html); form["change"] = "up:2";
        form["Input.Rows[0].ShowContactDetails"] = "false";
        form["Input.Rows[1].ShowCreditLimit"] = "false";
        form["Input.Rows[0].ColumnSpan"] = "6";
        using (var moved = await EditorPost(path, form, "Change")) html = await moved.Content.ReadAsStringAsync();
        form = EditorForm(html);
        Assert.That(form["Input.Rows[1].WidgetKey"], Is.EqualTo("sales.customer-open-orders"));
        Assert.That(form["Input.Rows[0].ColumnSpan"], Is.EqualTo("6"));
        form["Input.Rows[2].IsVisible"] = "false";
        using (var saved = await EditorPost(path, form))
        {
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await saved.Content.ReadAsStringAsync());
            Assert.That(saved.Headers.Location!.OriginalString, Is.EqualTo(customer));
        }
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var binding = await store.GetRoleOverride(CustomerScreens.Detail, "sales", default);
        Assert.That(binding.LayoutId, Is.Not.EqualTo(sharedId));
        var copy = await store.Get(binding.LayoutId!.Value, default);
        Assert.That(copy.IsDefault, Is.False);
        Assert.That(copy.Placements.Select(p => p.WidgetKey), Is.EqualTo(new[] { "sales.customer-details", "sales.customer-open-orders", "receivables.customer-terms" }));
        Assert.That(copy.Placements[0].Configuration.GetProperty("showContactDetails").GetBoolean(), Is.False);
        Assert.That(copy.Placements[2].Configuration.GetProperty("showCreditLimit").GetBoolean(), Is.False);
        Assert.That(copy.Placements[2].IsVisible, Is.False);
        Assert.That(copy.Placements.Select(p => p.Id).Intersect(shared.Placements.Select(p => p.Id)), Is.Empty);
        Assert.That((await store.Get(sharedId, default)).Version, Is.EqualTo(shared.Version));
        Assert.That((await store.GetRoleOverride(CustomerScreens.Detail, "accounting", default)).LayoutId, Is.EqualTo(sharedId));
        var detail = await client.GetStringAsync(customer + "/detail");
        Assert.That(detail, Does.Contain("Edit role layout").And.Contain("data-section-key=\"open-orders\"").And.Not.Contain("AR terms and credit"));
        html = await client.GetStringAsync(path); form = EditorForm(html);
        using (var reset = await EditorPost(path, new() { ["Input.RoleKey"] = "sales", ["Input.AssignmentVersion"] = form["Input.AssignmentVersion"], ["__RequestVerificationToken"] = form["__RequestVerificationToken"] }, "Reset"))
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await store.GetRoleOverride(CustomerScreens.Detail, "sales", default)).LayoutId, Is.Null);
        Assert.That((await client.GetStringAsync(customer + "/detail")), Does.Contain("AR terms and credit").And.Not.Contain("data-section-key=\"open-orders\""));
        Assert.That((await store.Get(copy.Id, default)).Id, Is.EqualTo(copy.Id), "Reset retains the saved alternative.");
    }

    [Test]
    public async Task Layout_editor_empty_save_remove_and_invalid_geometry_preserve_draft_and_do_not_save()
    {
        var path = CustomerTabPath(await Master("customers", null, "Layout validation")) + "/detail/layout";
        var form = EditorForm(await client.GetStringAsync(path));
        form["Input.Rows[0].ColumnSpan"] = "6"; form["Input.Rows[0].ColumnStart"] = "12";
        using (var invalid = await EditorPost(path, form))
        {
            var html = await invalid.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("Invalid widget grid coordinates"));
            Assert.That(EditorForm(html)["Input.Rows[0].ColumnSpan"], Is.EqualTo("6"));
        }
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.That((await store.GetRoleOverride(CustomerScreens.Detail, "sales", default)).Version, Is.Null);
        var html2 = await client.GetStringAsync(path);
        while (EditorForm(html2).Keys.Any(key => key.EndsWith(".WidgetKey", StringComparison.Ordinal)))
        {
            form = EditorForm(html2); form["change"] = "remove:0";
            using var removed = await EditorPost(path, form, "Change"); html2 = await removed.Content.ReadAsStringAsync();
        }
        Assert.That(html2, Does.Contain("Saving an empty layout"));
        using var saved = await EditorPost(path, EditorForm(html2));
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var current = await store.GetRoleLayoutEditState(CustomerScreens.Detail, "sales", default);
        Assert.That(current.Layout!.Placements, Is.Empty);
    }

    [Test]
    public async Task Layout_editor_stale_source_assignment_and_changed_Work_as_are_rejected_without_new_profiles()
    {
        var path = CustomerTabPath(await Master("customers", null, "Stale layout")) + "/detail/layout";
        var id = Guid.NewGuid(); var original = await SaveLayout(id, LayoutRequest("Inherited", LayoutPlacement("sales.customer-details")));
        var form = EditorForm(await client.GetStringAsync(path));
        await SaveLayout(id, LayoutRequest("Inherited changed", LayoutPlacement("sales.customer-details")) with { ExpectedVersion = original.Version });
        using (var staleSource = await EditorPost(path, form)) Assert.That(staleSource.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        form = EditorForm(await client.GetStringAsync(path));
        await BindRole(id, role: "sales");
        using (var staleAssignment = await EditorPost(path, form)) Assert.That(staleAssignment.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        form = EditorForm(await client.GetStringAsync(path));
        await SelectWorkRole(client, "accounting");
        using (var changedRole = await EditorPost(path, form))
        {
            Assert.That(changedRole.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(await changedRole.Content.ReadAsStringAsync(), Does.Contain("Work as changed"));
        }
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        Assert.That(await db.Layouts.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Layout_editor_owner_atomic_rollback_racing_saves_and_direct_permission_checks()
    {
        await using var scope = factory.Services.CreateAsyncScope(); var store = scope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        var state = await store.GetRoleLayoutEditState(CustomerScreens.Detail, "sales", default);
        var draft = Draft(state, LayoutPlacement("sales.customer-details"));
        await LayoutSql("CREATE FUNCTION ui.test_reject_editor() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'reject' USING ERRCODE='23514'; END $$; CREATE TRIGGER test_reject_editor BEFORE INSERT OR UPDATE ON ui.role_layout_overrides FOR EACH ROW EXECUTE FUNCTION ui.test_reject_editor(); SELECT @id", Guid.NewGuid());
        Assert.ThrowsAsync<DbUpdateException>(async () => await store.SaveRoleLayoutEdit(CustomerScreens.Detail, "sales", draft, default));
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        Assert.That(await db.Layouts.CountAsync(), Is.Zero); Assert.That(await db.Placements.CountAsync(), Is.Zero);
        await LayoutSql("DROP TRIGGER test_reject_editor ON ui.role_layout_overrides; DROP FUNCTION ui.test_reject_editor(); SELECT @id", Guid.NewGuid());
        async Task<bool> Save()
        {
            try { await store.SaveRoleLayoutEdit(CustomerScreens.Detail, "sales", draft, default); return true; }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.That(await Task.WhenAll(Save(), Save()), Is.EquivalentTo(new[] { true, false }));
        Assert.That(await db.Layouts.CountAsync(), Is.EqualTo(1));
        await using var deniedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyLayoutManagement>(); }));
        await using var deniedScope = deniedHost.Services.CreateAsyncScope(); var denied = deniedScope.ServiceProvider.GetRequiredService<ScreenLayoutStore>();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.SaveRoleLayoutEdit(CustomerScreens.Detail, "sales", draft, default));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.GetRoleLayoutEditState(CustomerScreens.Detail, "sales", default));
    }

    [Test]
    public async Task Layout_editor_requires_antiforgery_management_and_source_read_and_shows_unsupported_configuration()
    {
        var customer = CustomerTabPath(await Master("customers", null, "Editor access")); var path = customer + "/detail/layout";
        using (var noToken = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>())))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using var deniedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyLayoutManagement>(); }));
        using var denied = deniedHost.CreateClient();
        using (var forbidden = await denied.GetAsync(path)) Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await LayoutToken(denied);
        using (var forbiddenPost = await denied.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string> { ["Input.RoleKey"] = "sales" })))
            Assert.That(forbiddenPost.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using (var noBusinessHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, ArMustNotBeAuthorized>(); })))
        {
            using var noBusiness = noBusinessHost.CreateClient();
            Assert.That(await noBusiness.GetStringAsync(path), Does.Contain("Edit customer layout"), "The editor never authorizes or runs widget business reads.");
        }
        Assert.That(await denied.GetStringAsync(customer + "/detail"), Does.Not.Contain("Edit role layout"));
        var id = Guid.NewGuid(); var p = LayoutPlacement("sales.customer-details");
        await SaveLayout(id, LayoutRequest("Unsupported", p));
        await LayoutSql("UPDATE ui.widget_placements SET configuration_version=2 WHERE id=@id", p.Id);
        var html = await client.GetStringAsync(path);
        Assert.That(html, Does.Contain("settings have not been silently replaced"));
        using (var invalid = await EditorPost(path, EditorForm(html))) Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Remove widgets with unsupported configuration"));
        await using var noSourceHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s => { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer>(new DenyAssignedLayoutRead(id)); }));
        using var noSource = noSourceHost.CreateClient();
        using var blocked = await noSource.GetAsync(path);
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
