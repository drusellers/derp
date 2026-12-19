using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static Dictionary<string, string> WorkspaceForm(string html)
    {
        var form = Regex.Match(html, "<form\\b(?=[^>]*class=\"workspace-editor\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;
        Assert.That(form, Is.Not.Empty);
        var fields = new Dictionary<string, string>(); var roleIndex = 0;
        foreach (Match tag in Regex.Matches(form, "<input\\b[^>]*>"))
        {
            string Attribute(string key) => WebUtility.HtmlDecode(Regex.Match(tag.Value, "\\b" + key + "=\"([^\"]*)\"").Groups[1].Value);
            var name = Attribute("name");
            if (name == "" || Attribute("type") == "checkbox" && !tag.Value.Contains("checked=")) continue;
            if (name == "Input.RoleIds") name += $"[{roleIndex++}]";
            fields.TryAdd(name, Attribute("value"));
        }
        return fields;
    }
    [Test]
    public async Task Workspace_list_links_to_detail_and_create_drafts_publish_roles_without_overwriting_other_workspaces()
    {
        var list = await client.GetStringAsync("/settings/workspaces");
        Assert.That(list, Does.Contain("<h1>Workspaces</h1>").And.Contain("<table>").And.Contain("/settings/workspaces/new").And.Not.Contain("class=\"workspace-editor\""));
        var draft = await client.GetStringAsync("/settings/workspaces/new");
        Assert.That(draft, Does.Match("""(?s)<div class="workspace-editor-actions">\s*<button[^>]*>Add group to draft</button>\s*</div>\s*<div class="workspace-editor-actions workspace-editor-save-row">\s*<button[^>]*>Save workspace</button>\s*<a[^>]*>Discard draft / reload</a>"""));
        var fields = WorkspaceForm(draft);
        var id = fields["Input.Id"];
        fields["Input.Name"] = "<Shared custom>";
        fields["Input.RoleIds[0]"] = "accounting";
        fields["Input.RoleIds[1]"] = "purchasing";
        fields["command"] = "add-group";
        using var added = await EditorPost("/settings/workspaces/new", fields, "Draft");
        fields = WorkspaceForm(await added.Content.ReadAsStringAsync());
        fields["Input.Groups[0].Name"] = "Frequently used";
        fields["Input.Groups[0].AddDestination"] = "customers";
        fields["command"] = "add-link:0";
        using var linked = await EditorPost("/settings/workspaces/new", fields, "Draft");
        fields = WorkspaceForm(await linked.Content.ReadAsStringAsync());
        await using var scope = factory.Services.CreateAsyncScope(); var store = WorkspaceStore(scope.ServiceProvider);
        var before = await store.Read(default);
        Assert.That(before.Version, Is.Null);
        using var saved = await EditorPost("/settings/workspaces/new", fields, "Save");
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var path = "/settings/workspaces/" + id;
        Assert.That(saved.Headers.Location!.OriginalString, Is.EqualTo(path));
        var snapshot = await store.Read(default);
        Assert.That(snapshot.Document.Workspaces.Select(w => w.Id), Is.EqualTo(before.Document.Workspaces.Select(w => w.Id).Append(Guid.Parse(id))));
        var custom = snapshot.Document.Workspaces[^1];
        Assert.That(custom.Id.ToString(), Is.EqualTo(id));
        Assert.That(custom.Name, Is.EqualTo("<Shared custom>"));
        Assert.That(custom.RoleIds, Is.EquivalentTo(new[] { "accounting", "purchasing" }));
        Assert.That(snapshot.Document.Workspaces.Where(w => w.Id != custom.Id).SelectMany(w => w.RoleIds!), Does.Not.Contain("accounting").And.Not.Contain("purchasing"));
        Assert.That(snapshot.Document.Workspaces.Single(w => w.Name == "Purchasing & Payables").RoleIds, Does.Contain("payables"));
        Assert.That(await client.GetStringAsync(path), Does.Contain("&lt;Shared custom&gt;").And.Not.Contain("value=\"<Shared custom>\""));
        using var accounting = factory.CreateClient(); accounting.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=accounting");
        var page = await accounting.GetStringAsync("/pages");
        var nav = Regex.Match(page, """<nav class="workspace-nav".*?</nav>""", RegexOptions.Singleline).Value;
        Assert.That(nav, Does.Contain("&lt;Shared custom&gt;").And.Contain(">Customers</a>").And.Not.Contain("Apply workspace"));
    }
    [Test]
    public async Task Workspace_detail_stale_save_retains_draft_revision_and_rejects_retargeting_and_missing_antiforgery()
    {
        var path = "/settings/workspaces/11111111-1111-4111-8111-111111111111";
        var fields = WorkspaceForm(await client.GetStringAsync(path));
        fields["Input.Name"] = "Keep my draft";
        await using var scope = factory.Services.CreateAsyncScope(); var store = WorkspaceStore(scope.ServiceProvider);
        var before = await store.Read(default);
        await store.Save(null, before.Document, default);
        using var stale = await EditorPost(path, fields, "Save");
        var html = await stale.Content.ReadAsStringAsync();
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(WorkspaceForm(html)["Input.ExpectedVersion"], Is.Empty);
        Assert.That(html, Does.Contain("Keep my draft"));
        fields = WorkspaceForm(await client.GetStringAsync(path));
        fields["Input.Id"] = "44444444-4444-4444-8444-444444444444";
        using var forged = await EditorPost(path, fields, "Save");
        Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var unknown = await client.GetAsync("/settings/workspaces/" + Guid.NewGuid());
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var invalidRoute = await client.GetAsync("/settings/workspaces/invalid");
        Assert.That(invalidRoute.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var noToken = await client.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(new Dictionary<string,string>()));
        Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
    [Test]
    public async Task Workspace_detail_native_group_actions_reorder_remove_and_deactivate()
    {
        const string path = "/settings/workspaces/11111111-1111-4111-8111-111111111111";
        var fields = WorkspaceForm(await client.GetStringAsync(path));
        async Task Draft(string command)
        {
            fields["command"] = command;
            using var response = await EditorPost(path, fields, "Draft");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            fields = WorkspaceForm(await response.Content.ReadAsStringAsync());
        }
        await Draft("move-link:0:0:1");
        Assert.That(fields["Input.Groups[0].Destinations[0]"], Is.EqualTo("sales-approvals"));
        await Draft("remove-link:0:0");
        await Draft("add-group");
        fields["Input.Groups[3].Name"] = "Extra";
        var firstGroup = fields["Input.Groups[0].Name"];
        await Draft("move-group:3:0");
        Assert.That(fields["Input.Groups[0].Name"], Is.EqualTo("Extra"));
        Assert.That(fields["Input.Groups[1].Name"], Is.EqualTo(firstGroup));
        await Draft("remove-group:0");
        fields["Input.Active"] = "false";
        fields["Input.Position"] = "5"; // Obsolete posts cannot reorder a workspace.
        using var saved = await EditorPost(path, fields, "Save");
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        await using var scope = factory.Services.CreateAsyncScope(); var snapshot = await WorkspaceStore(scope.ServiceProvider).Read(default);
        Assert.That(snapshot.Document.Workspaces[0].Active, Is.False);
        Assert.That(snapshot.Document.Workspaces[0].Groups[0].Destinations, Does.Not.Contain("sales-approvals"));
        Assert.That(snapshot.Document.Workspaces[0].RoleIds, Is.EquivalentTo(new[] { "sales", "receivables" }));
        fields = WorkspaceForm(await client.GetStringAsync(path)); fields["Input.Active"] = "true";
        using var reactivated = await EditorPost(path, fields, "Save");
        Assert.That(reactivated.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }
    [Test]
    public async Task Workspace_list_reorder_validates_the_full_order_and_rejects_stale_submissions()
    {
        const string path = "/settings/workspaces";
        var html = await client.GetStringAsync(path);
        var form = Regex.Match(html, """<form\b[^>]*data-workspace-order[^>]*>.*?</form>""", RegexOptions.Singleline).Value;
        string Field(string name) => Regex.Match(form, $"<input(?=[^>]* name=\"{name}\")[^>]* value=\"([^\"]*)\"").Groups[1].Value;
        var token = Field("__RequestVerificationToken");
        Assert.That(token, Is.Not.Empty);
        var displayed = Regex.Matches(form, "name=\"order\" value=\"([^\"]+)\"").Select(m => Guid.Parse(m.Groups[1].Value)).ToArray();
        await using var scope = factory.Services.CreateAsyncScope();
        var store = WorkspaceStore(scope.ServiceProvider);
        var before = await store.Read(default);
        Assert.That(displayed, Is.EqualTo(before.Document.Workspaces.Select(w => w.Id)));
        var reversed = displayed.Reverse().ToArray();
        Task<HttpResponseMessage> Post(IEnumerable<Guid> ids, string? antiforgery) =>
            client.PostAsync(path + "?handler=Reorder", new FormUrlEncodedContent(ids.Select(id => KeyValuePair.Create("order", id.ToString()))
                .Append(KeyValuePair.Create("expectedVersion", Field("expectedVersion")))
                .Append(KeyValuePair.Create("__RequestVerificationToken", antiforgery ?? ""))));

        using var missingToken = await Post(reversed, null);
        Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        foreach (var invalidOrder in new[] { displayed.Skip(1), displayed.Skip(1).Append(displayed[^1]), displayed.Skip(1).Append(Guid.NewGuid()) })
        {
            using var invalid = await Post(invalidOrder, token);
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("The order must include every workspace exactly once."));
        }
        Assert.That((await store.Read(default)).Version, Is.EqualTo(before.Version));

        using var saved = await Post(reversed, token);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var after = await store.Read(default);
        Assert.That(after.Document.Workspaces.Select(w => w.Id), Is.EqualTo(reversed));
        foreach (var workspace in after.Document.Workspaces)
        {
            var original = before.Document.Workspaces.Single(w => w.Id == workspace.Id);
            Assert.That(workspace.Name, Is.EqualTo(original.Name));
            Assert.That(workspace.RoleIds, Is.EqualTo(original.RoleIds));
        }
        using var stale = await Post(displayed, token);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await store.Read(default)).Version, Is.EqualTo(after.Version));
    }

    private sealed class DenyNavigationManagement : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation is not ("ReadWorkspaceNavigation" or "ManageWorkspaceNavigation"));
    }
    [Test]
    public async Task Workspace_management_denial_does_not_block_public_presentation_metadata()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        { s.RemoveAll<IOperationAuthorizer>(); s.AddSingleton<IOperationAuthorizer, DenyNavigationManagement>(); }));
        using var browser = host.CreateClient();
        foreach (var path in new[] { "/settings/workspaces", "/settings/workspaces/new", "/settings/workspaces/11111111-1111-4111-8111-111111111111" })
            using (var denied = await browser.GetAsync(path)) Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var scope = host.Services.CreateAsyncScope(); var store = WorkspaceStore(scope.ServiceProvider);
        var defaults = new WorkspaceNavigationRegistry(new NavigationRegistry()).Defaults;
        Assert.That((await store.Effective(default)).Document.Workspaces.Select(w => w.Id), Is.EqualTo(defaults.Workspaces.Select(w => w.Id)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.Read(default));
        Assert.That(await browser.GetStringAsync("/pages"), Does.Not.Contain("href=\"/settings/workspaces\""));
        Assert.That(await browser.GetStringAsync("/settings"), Does.Not.Contain("href=\"/settings/workspaces\""));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.Save(null, defaults, default));
    }
}
