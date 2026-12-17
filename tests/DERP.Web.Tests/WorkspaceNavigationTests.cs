using System.Text.Json;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed class WorkspaceNavigationTests
{
    private readonly WorkspaceNavigationRegistry catalog = new(new NavigationRegistry());
    [Test]
    public void Workspace_document_is_bounded_typed_and_preserves_intentionally_empty_workspaces()
    {
        var defaults = catalog.Defaults;
        Assert.That(WorkspaceNavigationValidation.Normalize(defaults, catalog).Workspaces, Has.Count.EqualTo(6));
        var first = defaults.Workspaces[0];
        WorkspaceDocument Single(WorkspaceDefinition w) => new(1, [w]);
        Assert.That(WorkspaceNavigationValidation.Normalize(Single(first with { Groups = [] }), catalog).Workspaces[0].Groups, Is.Empty);
        foreach (var invalid in new[] { Single(first with { Active = false }), Single(first with { Id = Guid.Empty }),
            Single(first with { Name = new string('a', 201) }), Single(first with { Name = "   " }), new WorkspaceDocument(2, defaults.Workspaces),
            Single(first with { Groups = [new("Links", Enumerable.Range(0,65).Select(i => "page-" + i).ToArray())] }),
            new WorkspaceDocument(1, [first, first]),
            Single(first with { RoleIds = ["unknown"] }), Single(first with { RoleIds = ["sales", "sales"] }),
            new WorkspaceDocument(1, [first, defaults.Workspaces[1] with { RoleIds = ["sales"] }]),
            Single(first with { Groups = [new("Links", ["unknown"])] }),
            Single(first with { Groups = [new("Links", ["customers", "customers"])] }),
            Single(first with { Groups = [new("Links", ["https://example.com"])] }),
            Single(first with { Groups = Enumerable.Range(0, 13).Select(_ => new WorkspaceGroup("Group", [])).ToArray() }),
            new WorkspaceDocument(1, Enumerable.Range(0,33).Select(i => first with { Id = Guid.NewGuid(), Name = i.ToString() }).ToArray()) })
            Assert.Throws<ArgumentException>(() => WorkspaceNavigationValidation.Normalize(invalid, catalog));
        var legacy = "{\"formatVersion\":1,\"workspaces\":[{\"id\":\"11111111-1111-4111-8111-111111111111\",\"name\":\"Legacy\",\"active\":true,\"groups\":[]}]}";
        Assert.That(WorkspaceNavigationValidation.Parse(legacy, 1, catalog).Workspaces[0].RoleIds, Is.Empty);
        var retired = Single(first with { Groups = [new("Retired", ["retired-page"])] });
        Assert.That(WorkspaceNavigationValidation.Parse(JsonSerializer.Serialize(retired, WorkspaceNavigationValidation.Json), 1, catalog).Workspaces, Has.Count.EqualTo(1));
        Assert.Throws<ArgumentException>(() => WorkspaceNavigationValidation.Parse(new string('a', WorkspaceNavigationValidation.MaximumBytes + 1), 1, catalog));
        var tooLarge = new WorkspaceDocument(1, Enumerable.Range(0,32).Select(i => first with
        {
            Id = Guid.NewGuid(), Name = new string('界', 198) + i,
            Groups = Enumerable.Range(0,12).Select(_ => new WorkspaceGroup(new string('界',200), [])).ToArray()
        }).ToArray());
        Assert.Throws<ArgumentException>(() => WorkspaceNavigationValidation.Normalize(tooLarge, catalog));
        Assert.Throws<JsonException>(() => WorkspaceNavigationValidation.Parse("{\"formatVersion\":1,\"workspaces\":[],\"url\":\"/\"}", 1, catalog));
    }
}

public sealed partial class WebWriteTests
{
    private WorkspaceNavigationStore WorkspaceStore(IServiceProvider provider) => new(provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System,
        provider.GetRequiredService<ICurrentActor>(), provider.GetRequiredService<IOperationAuthorizer>(), new WorkspaceNavigationRegistry(new NavigationRegistry()));
    [Test]
    public async Task Workspace_removed_code_destination_is_omitted_at_runtime_and_flagged_in_the_editor()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = WorkspaceStore(scope.ServiceProvider);
        var initial = await store.Read(default);
        await store.Save(null, initial.Document, default);
        var changed = initial.Document with { Workspaces = initial.Document.Workspaces.Select((w, i) => i == 0
            ? w with { Groups = [new("Retired", ["retired-page", "customers"])] } : w).ToArray() };
        var payload = JsonSerializer.Serialize(changed, WorkspaceNavigationValidation.Json);
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ui.workspace_navigation SET payload = {payload}::jsonb");
        var page = await client.GetStringAsync("/pages");
        Assert.That(page, Does.Not.Contain("retired-page").And.Contain("/master-data/customers"));
        var detailPath = "/settings/workspaces/" + initial.Document.Workspaces[0].Id;
        var editor = await client.GetStringAsync(detailPath);
        Assert.That(editor, Does.Contain("Unknown destination: retired-page"));
        using var rejected = await EditorPost(detailPath, WorkspaceForm(editor), "Save");
        Assert.That(await rejected.Content.ReadAsStringAsync(), Does.Contain("Remove unknown destinations before saving"));
    }

    [Test]
    public async Task Workspace_role_binding_moves_atomically_and_concurrent_detail_editors_cannot_steal_bindings()
    {
        await using var scope = factory.Services.CreateAsyncScope(); var store = WorkspaceStore(scope.ServiceProvider);
        var initial = await store.Read(default);
        var finance = initial.Document.Workspaces[3] with { RoleIds = ["accounting", "sales"] };
        await store.SaveWorkspace(null, finance, false, default);
        var saved = await store.Read(default);
        Assert.That(saved.Document.Workspaces[0].RoleIds, Is.EqualTo(new[] { "receivables" }));
        Assert.That(saved.Document.Workspaces[3].RoleIds, Is.EqualTo(new[] { "accounting", "sales" }));
        async Task<bool> Race(int target)
        {
            try
            {
                var workspace = saved.Document.Workspaces[target];
                await store.SaveWorkspace(saved.Version, workspace with { RoleIds = (workspace.RoleIds ?? []).Append("warehouse").ToArray() }, false, default);
                return true;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.That(await Task.WhenAll(Race(0), Race(1)), Is.EquivalentTo(new[] { true, false }));
        var after = await store.Read(default);
        Assert.That(after.Document.Workspaces.Count(w => w.RoleIds!.Contains("warehouse")), Is.EqualTo(1));
        Assert.That(after.Document.Workspaces[2].RoleIds, Is.EqualTo(new[] { "planning" }));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => store.SaveWorkspace(saved.Version, finance, false, default));
        Assert.ThrowsAsync<ArgumentException>(() => store.SaveWorkspace(after.Version, finance, true, default));
        Assert.ThrowsAsync<KeyNotFoundException>(() => store.SaveWorkspace(after.Version, finance with { Id = Guid.NewGuid() }, false, default));
        await store.Save(after.Version, new(1, [finance]), default);
        var lastActive = await store.Read(default);
        Assert.ThrowsAsync<ArgumentException>(() => store.SaveWorkspace(lastActive.Version, finance with { Active = false }, false, default));
    }

    [Test]
    public async Task Roles_list_reflects_workspace_reassignment_and_inactive_binding_fallback()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = WorkspaceStore(scope.ServiceProvider);
        var initial = await store.Read(default);
        var finance = initial.Document.Workspaces.Single(w => w.RoleIds!.Contains("accounting"));
        await store.SaveWorkspace(initial.Version, finance with { RoleIds = ["accounting", "sales"] }, false, default);

        async Task<string> SalesRow() => System.Text.RegularExpressions.Regex.Match(await client.GetStringAsync("/settings/roles"),
            """<th scope="row">Sales</th>.*?</tr>""", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.That(await SalesRow(), Does.Contain(">Finance</a>").And.Not.Contain("(fallback)"));

        var changed = await store.Read(default);
        await store.SaveWorkspace(changed.Version, finance with { Active = false, RoleIds = ["accounting", "sales"] }, false, default);
        Assert.That(await SalesRow(), Does.Contain(">Sales &amp; Receivables</a>").And.Contain("(fallback)"));
    }

    [Test]
    public async Task Workspace_uses_the_Open_Work_explicit_role_query_ahead_of_the_role_cookie()
    {
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=accounting");
        var html = await client.GetStringAsync("/open-work?role=warehouse");
        Assert.That(html, Does.Contain(">Inventory &amp; Warehouse</p>"));
        var nav = System.Text.RegularExpressions.Regex.Match(html, """<nav class="workspace-nav".*?</nav>""", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.That(nav, Does.Contain(">Bin stock</a>").And.Not.Contain(">Journals</a>"));
    }

    [Test]
    public async Task Workspace_store_defaults_audits_serializes_CAS_and_protects_downgrade()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = WorkspaceStore(scope.ServiceProvider);
        var initial = await store.Read(default);
        Assert.That(initial.Version, Is.Null);
        await store.Save(null, initial.Document, default);
        var saved = await store.Read(default);
        Assert.That(saved.Version, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => store.Save(null, initial.Document, default));
        async Task<bool> Race(string name)
        {
            try
            {
                await store.Save(saved.Version, saved.Document with { Workspaces = saved.Document.Workspaces.Select((w,i) => i == 0 ? w with { Name = name } : w).ToArray() }, default);
                return true;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.That(await Task.WhenAll(Race("Race A"), Race("Race B")), Is.EquivalentTo(new[] { true, false }));
        await using var db = new UiDbContext(ModuleContexts.Options<UiDbContext>("ui", connectionString));
        var row = await db.WorkspaceNavigation.AsNoTracking().SingleAsync();
        Assert.That(row.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(row.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(row.ModifiedAt, Is.Not.Null);
        Assert.That(row.Version, Is.Not.EqualTo(saved.Version));
        // Valid JSONB but invalid application payload falls back safely without clearing its CAS revision.
        await db.Database.ExecuteSqlRawAsync("UPDATE ui.workspace_navigation SET payload = '{{}}'::jsonb");
        var fallback = await store.Effective(default);
        Assert.That(fallback.Diagnostic, Is.Not.Null);
        Assert.That(fallback.Document.Workspaces.Select(w => w.Id), Is.EqualTo(initial.Document.Workspaces.Select(w => w.Id)));
        Assert.That(fallback.Version, Is.Not.EqualTo(row.Version));
        Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261202221247_RoleLayoutOverrides"));
    }
}
