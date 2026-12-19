using DERP.Abstractions;
using DERP.Abstractions.Modules;
using DERP.ApplicationComposition;
using DERP.ModuleManagement;

namespace DERP.ModuleManagement.Tests;

public sealed class ModuleRegistryTests
{
    [Test]
    public void Shared_composition_has_owner_definitions_and_preserves_subsystem_keys()
    {
        var registry = DerpModules.CreateRegistry();
        Assert.That(registry.All, Has.Count.EqualTo(35));
        Assert.That(registry.Get("wms.stock").AssemblyName, Is.EqualTo("DERP.Stock"));
        Assert.That(registry.Get("stock"), Is.SameAs(registry.Get("DERP.Stock")));
        Assert.That(registry.Get("inventory").QualifiedKey, Is.EqualTo("ims.inventory"));
        Assert.That(registry.All.Count(m => m.Subsystem is not null), Is.EqualTo(13));
        Assert.That(registry.Get("warehouse-execution").Dependencies, Does.Contain("DERP.SalesOperations"));
        Assert.That(registry.All.Any(m => m.Category == "hosts"), Is.False);
        Assert.That(registry.All.Select(m => m.AssemblyName), Is.Unique);
    }

    [Test]
    public void Registry_freezes_mutable_inputs_including_nested_permission_lists()
    {
        var permissions = new List<string> { "read" };
        var operations = new List<ModuleOperationDefinition> { Operation("a.list", permissions) };
        var definitions = new List<IModule> { new TestModule(Definition() with
        {
            Operations = operations, Permissions = [new("read", "Read definitions")]
        }) };
        var registry = new ModuleRegistry(definitions);
        permissions.Clear(); operations.Clear(); definitions.Clear();
        Assert.That(registry.Get("a").Operations.Single().Permissions, Is.EqualTo(new[] { "read" }));
        Assert.That(registry.All, Has.Count.EqualTo(1));
    }

    [Test]
    public void Registry_rejects_duplicates_unknown_dependencies_permissions_and_owners()
    {
        var module = new TestModule(Definition());
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([module, module]));
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([new TestModule(Definition() with { Dependencies = ["missing"] })]));
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([new TestModule(Definition() with { Operations = [Operation("a.list", ["missing"])] })]));
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([module], [Surface("missing")]));
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([module], [Surface("DERP.A") with { Executable = true }]));
        Assert.Throws<ArgumentException>(() => new ModuleRegistry([module], [Surface("DERP.A") with { OperationId = "missing" }]));
    }

    [Test]
    public void Capability_projection_rejects_duplicate_ids_within_or_across_modules()
    {
        var capability = Capability("a.list");
        var first = Definition() with
        {
            BusinessCapabilities = [capability],
            Operations = [Operation("a.list", []) with { BusinessCapabilityId = capability.Id }]
        };
        var second = new ModuleDefinition("b", "DERP.B", "B", "B module", "platform")
        {
            BusinessCapabilities = [capability],
            Operations = [Operation("b.list", []) with { BusinessCapabilityId = capability.Id }]
        };

        Assert.That(Assert.Throws<ArgumentException>(() => new ModuleRegistry([
            new TestModule(first with { BusinessCapabilities = [capability, capability] })
        ]))!.Message, Does.Contain("duplicate business capability ID"));
        Assert.That(Assert.Throws<ArgumentException>(() => new ModuleRegistry([
            new TestModule(first), new TestModule(second)
        ]))!.Message, Does.Contain("duplicate business capability ID"));
    }

    [TestCase("missing")]
    [TestCase("another-module")]
    [TestCase("infrastructure")]
    [TestCase("no-operation")]
    [TestCase("invalid-id")]
    public void Capability_projection_rejects_invalid_relationships(string scenario)
    {
        var capability = Capability(scenario == "invalid-id" ? "a.Bad_ID" : "a.list");
        var operation = Operation("a.list", []) with { BusinessCapabilityId = capability.Id };
        var module = new TestModule(Definition() with
        {
            BusinessCapabilities = scenario is "missing" or "another-module" ? [] : [capability],
            Operations = [scenario switch
            {
                "infrastructure" => operation with { IsInfrastructure = true },
                // Equal text does not implicitly link the operation.
                "no-operation" => operation with { BusinessCapabilityId = null },
                _ => operation
            }]
        });
        var otherModule = new TestModule(new("b", "DERP.B", "B", "B module", "platform")
        {
            BusinessCapabilities = [capability],
            Operations = [Operation("b.list", []) with { BusinessCapabilityId = capability.Id }]
        });
        IModule[] modules = scenario == "another-module" ? [module, otherModule] : [module];

        Assert.Throws<ArgumentException>(() => new ModuleRegistry(modules));
    }

    [Test]
    public void Capability_projection_preserves_published_identity_and_freezes_contributions()
    {
        var capability = Capability("former-owner.list");
        var capabilities = new List<BusinessCapabilityDefinition> { capability };
        var operations = new List<ModuleOperationDefinition>
        {
            Operation("a.second", []) with { BusinessCapabilityId = new("former-owner.list") },
            Operation("a.first", []) with { BusinessCapabilityId = capability.Id }
        };
        var registry = new ModuleRegistry([new TestModule(Definition() with
        {
            BusinessCapabilities = capabilities,
            Operations = operations
        })]);

        capabilities.Clear();
        operations.Clear();
        var projected = registry.GetBusinessCapability(new("former-owner.list"));

        Assert.That(projected, Is.SameAs(registry.BusinessCapabilities.Single()));
        Assert.That(projected.ModuleKey, Is.EqualTo("a"));
        Assert.That(projected.Operations.Select(o => o.Id), Is.EqualTo(new[] { "a.first", "a.second" }));
        Assert.That(registry.Get("a").BusinessCapabilities, Is.EqualTo(new[] { capability }));
        Assert.Throws<KeyNotFoundException>(() => registry.GetBusinessCapability(new("a.list")));
    }

    [Test]
    public void Adapter_registration_does_not_create_execution_or_change_module_operations()
    {
        var module = new TestModule(Definition() with { Operations = [Operation("a.list", [])] });
        var without = new ModuleRegistry([module]);
        var with = new ModuleRegistry([module], [Surface("DERP.A") with { OperationId = "a.list", Executable = true }]);
        Assert.That(without.Surface("a").Surfaces, Is.Empty);
        Assert.That(with.Surface("a").Surfaces.Single().Executable, Is.True);
        Assert.That(with.Surface("a").Module.Operations, Is.EqualTo(without.Get("a").Operations));
    }

    [Test]
    public async Task Queries_require_permission_before_access_and_enforce_bounds()
    {
        var registry = DerpModules.CreateRegistry();
        var denied = new ModuleQueries(registry, new Authorizer(false));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.ListModules(new()));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.GetModule("stock"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.GetModuleSurface("stock"));
        var allowed = new ModuleQueries(registry, new Authorizer(true));
        Assert.ThrowsAsync<ArgumentException>(async () => await allowed.ListModules(new(Limit: 101)));
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await allowed.GetModule("unknown"));
        var page = await allowed.ListModules(new(Subsystem: "wms", Limit: 1));
        Assert.That(page.Total, Is.EqualTo(3));
        Assert.That(page.Modules, Has.Count.EqualTo(1));
        Assert.That((await allowed.GetModuleSurface("stock")).Module.QualifiedKey, Is.EqualTo("wms.stock"));
    }

    [Test]
    public async Task Schemas_are_exported_only_from_registered_typed_contracts_after_authorization()
    {
        var registry = DerpModules.CreateRegistry();
        var queries = new ModuleQueries(registry, new Authorizer(true));
        foreach (var operation in registry.Get("module-management").Operations)
        {
            var schema = await queries.GetOperationSchemas(new("module-management", operation.Id));
            Assert.That(schema.Request.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Object));
            Assert.That(schema.Result.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Object));
        }
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await queries.GetOperationSchemas(new("module-management", "System.IO.File")));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await new ModuleQueries(registry, new Authorizer(false))
            .GetOperationSchemas(new("module-management", "modules.list")));
    }

    [Test]
    public async Task Every_declared_application_signature_has_an_exportable_contract_without_executing_it()
    {
        var registry = DerpModules.CreateRegistry();
        var queries = new ModuleQueries(registry, new Authorizer(true));
        var failures = new List<string>();
        foreach (var module in registry.All)
        foreach (var operation in module.Operations)
        {
            try { await queries.GetOperationSchemas(new(module.QualifiedKey, operation.Id)); }
            catch (Exception error) { failures.Add(operation.Id + ": " + error.Message); }
        }
        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void Composition_covers_all_non_host_source_projects_and_retains_owned_business_resources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var source = Path.Combine(root!.FullName, "src");
        var projects = Directory.EnumerateFiles(source, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(source, path).Split(Path.DirectorySeparatorChar).Any(segment => segment is "hosts" or "bin" or "obj"))
            .Select(Path.GetFileNameWithoutExtension).ToArray();
        var registry = DerpModules.CreateRegistry();
        Assert.That(registry.All.Select(m => m.AssemblyName), Is.EquivalentTo(projects));
        Assert.That(registry.Get("edi-integration").Resources.Select(r => r.Id), Is.EquivalentTo(new[]
        {
            "edi.partners", "edi.documents", "edi.transactions", "edi.processing-attempts", "edi.partner-item-references", "edi.partner-location-references"
        }));
        Assert.That(registry.Get("stock").Resources.Single().Id, Is.EqualTo("stock.movements"));
        Assert.That(registry.All.SelectMany(m => m.Resources).Select(r => r.Id), Is.Unique);
    }

    [Test]
    public void New_definitions_default_to_unreviewed_but_the_adopted_repository_inventory_is_reviewed()
    {
        Assert.That(Definition().PublicSurfaceReviewed, Is.False);
        Assert.That(DerpModules.CreateRegistry().All.All(m => m.PublicSurfaceReviewed), Is.True);
    }

    private static BusinessCapabilityDefinition Capability(string id) => new(new(id), "List", "List business records.");
    private static ModuleDefinition Definition() => new("a", "DERP.A", "A", "A module", "platform");
    private static ModuleOperationDefinition Operation(string id, IReadOnlyList<string> permissions) =>
        new(id, "List", "Inspect definitions", ModuleOperationKind.Query, typeof(string), typeof(string[]), permissions);
    private static ModuleSurfaceContribution Surface(string owner) => new(owner, "operation", "a.list.cli", "List", "cli", "a list", false, []);
    private sealed record TestModule(ModuleDefinition Definition) : IModule;
    private sealed class Authorizer(bool allowed) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Assert.That(operation, Is.EqualTo(ModuleQueries.ReadPermission));
            Assert.That(resourceId, Is.EqualTo(Guid.Empty));
            return Task.FromResult(allowed);
        }
    }
}
