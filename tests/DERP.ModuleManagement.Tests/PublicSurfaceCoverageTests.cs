using System.Reflection;
using DERP.Abstractions.Modules;
using DERP.ApplicationComposition;
using DERP.ModuleManagement;

namespace DERP.ModuleManagement.Tests;

public sealed class PublicSurfaceCoverageTests
{
    [Test]
    public void Application_facade_methods_are_explicitly_registered_not_discovered_at_execution_time()
    {
        var extra = new[] { "DataLoader", "DataDirectoryReader", "DataSetValidator", "X12Codec", "X12SupportCatalog" };
        // These are trusted transaction/context plumbing, not independently executable application operations.
        var infrastructure = new[] { "LlmStore", "SupplierItemSetup" };
        var missing = new List<string>();
        foreach (var registration in DerpModules.CreateDefinitions())
        {
            var module = registration.Definition;
            var declared = module.Operations.Select(o => o.ServiceMethod + "(" + string.Join(",", o.Parameters.Select(p => p.Type.FullName)) + ")").ToHashSet();
            var types = registration.GetType().Assembly.GetExportedTypes().Where(t => !t.IsGenericTypeDefinition && !t.IsInterface
                && !infrastructure.Contains(t.Name) && t.GetMethod("<Clone>$") is null
                && (extra.Contains(t.Name) || new[] { "Operations", "Accounting", "Reports", "Inquiry", "Maintenance", "Store", "Service" }.Any(t.Name.EndsWith)));
            foreach (var type in types)
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (method.IsSpecialName || method.IsGenericMethodDefinition || method.Name == "Require"
                    || method.GetParameters().Any(p => p.ParameterType.IsByRef || p.ParameterType.Name.EndsWith("DbContext")
                        || p.ParameterType.Name is "NpgsqlTransaction" or "NpgsqlConnection"
                        || typeof(Delegate).IsAssignableFrom(p.ParameterType))) continue;
                var signature = type.FullName + "." + method.Name + "(" + string.Join(",", method.GetParameters()
                    .Where(p => p.ParameterType != typeof(CancellationToken)).Select(p => p.ParameterType.FullName)) + ")";
                if (!declared.Contains(signature)) missing.Add(signature);
            }
        }
        Assert.That(missing, Is.Empty);
    }

    [Test]
    public void Declared_membership_matches_source_placement_without_a_json_membership_registry()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var source = Path.Combine(root!.FullName, "src");
        var projects = Directory.EnumerateFiles(source, "*.csproj", SearchOption.AllDirectories)
            .Where(p => !Path.GetRelativePath(source, p).Split(Path.DirectorySeparatorChar).Any(s => s is "obj" or "bin" or "hosts"))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p)!, p => Path.GetRelativePath(source, p).Split(Path.DirectorySeparatorChar));
        foreach (var module in DerpModules.CreateRegistry().All)
        {
            var segments = projects[module.AssemblyName];
            Assert.That(module.Category, Is.EqualTo(segments[0]), module.AssemblyName);
            if (segments[0] == "subsystems") Assert.That(module.Subsystem?.Key, Is.EqualTo(segments[1]), module.AssemblyName);
            else Assert.That(module.Subsystem, Is.Null, module.AssemblyName);
        }
        Assert.That(File.Exists(Path.Combine(source, "subsystems", "catalog.json")), Is.False);
    }

    [Test]
    public void Mutating_and_read_only_operations_have_deliberate_classifications()
    {
        var operations = DerpModules.CreateRegistry().All.SelectMany(m => m.Operations).ToArray();
        Assert.That(operations.Single(o => o.ServiceMethod == "DERP.WarehouseManagement.WarehouseExecutionOperations.Ready").Kind, Is.EqualTo(ModuleOperationKind.Command));
        Assert.That(operations.Single(o => o.ServiceMethod == "DERP.EdiIntegration.PartnerOperations.ForVendor").Kind, Is.EqualTo(ModuleOperationKind.Query));
        Assert.That(operations.Single(o => o.ServiceMethod == "DERP.GL.GlReports.TrialBalanceAsync").Kind, Is.EqualTo(ModuleOperationKind.Query));
        Assert.That(operations.Single(o => o.ServiceMethod == "DERP.Customers.CustomerMasterOperations.Create").Kind, Is.EqualTo(ModuleOperationKind.Command));
    }

    [TestCase("sales-operations", "sales-operations.submit-sales-order",
        "sales-operations.sales-accounting.submit-order", "sales-operations.sales-accounting.submit-order-2")]
    [TestCase("wms.warehouse-execution", "wms.warehouse-execution.confirm-pick",
        "wms.warehouse-execution.warehouse-execution-operations.confirm-pick")]
    [TestCase("fms.general-ledger", "fms.general-ledger.gl-reports.trial-balance",
        "fms.general-ledger.gl-reports.trial-balance")]
    public void Capabilities_project_real_operations_from_their_owner(string owner, string id, params string[] operationIds)
    {
        var registry = DerpModules.CreateRegistry();
        var capability = registry.GetBusinessCapability(new(id));
        var module = registry.Get(owner);

        Assert.That(capability.ModuleKey, Is.EqualTo(module.QualifiedKey));
        Assert.That(capability.Capability, Is.SameAs(module.BusinessCapabilities.Single(c => c.Id.Value == id)));
        Assert.That(capability.Operations.Select(o => o.Id), Is.EqualTo(operationIds));
        foreach (var operation in capability.Operations)
        {
            Assert.That(operation, Is.SameAs(module.Operations.Single(o => o.Id == operation.Id)));
            Assert.That(operation.BusinessCapabilityId, Is.EqualTo(capability.Capability.Id));
        }
    }

    [Test]
    public void Existing_inventory_distinguishes_infrastructure_and_unadopted_operations()
    {
        var registry = DerpModules.CreateRegistry();
        var infrastructure = registry.Get("module-management").Operations.Single(o => o.Id == "modules.list");
        var unadopted = registry.Get("wms.warehouse-execution").Operations
            .Single(o => o.ServiceMethod == "DERP.WarehouseManagement.WarehouseExecutionOperations.Ready");

        Assert.That(infrastructure.IsInfrastructure, Is.True);
        Assert.That(infrastructure.BusinessCapabilityId, Is.Null);
        Assert.That(unadopted.IsInfrastructure, Is.False);
        Assert.That(unadopted.BusinessCapabilityId, Is.Null);
        Assert.That(registry.BusinessCapabilities.SelectMany(c => c.Operations), Does.Not.Contain(infrastructure).And.Not.Contain(unadopted));
    }

    [Test]
    public void Explicit_method_registration_and_capability_projection_do_not_execute_application_code()
    {
        var id = new BusinessCapabilityId("test.inspect");
        var operation = ModuleOperation.ForMethod(typeof(ExplosiveService), "test.inspect", "Inspect", "Metadata only",
            ModuleOperationKind.Query, nameof(ExplosiveService.Inspect), [typeof(string), typeof(CancellationToken)])
            with { BusinessCapabilityId = id };
        var registry = new ModuleRegistry([new TestModule(new("test", "DERP.Test", "Test", "Test module", "platform")
        {
            Operations = [operation],
            BusinessCapabilities = [new(id, "Inspect", "Inspect a record.")]
        })]);
        var projected = registry.GetBusinessCapability(id).Operations.Single();

        Assert.That(projected.ResultType, Is.EqualTo(typeof(string)));
        Assert.That(projected.Parameters.Single().Name, Is.EqualTo("key"));
    }

    private sealed record TestModule(ModuleDefinition Definition) : IModule;
    public sealed class ExplosiveService
    {
        public Task<string> Inspect(string key, CancellationToken ct) => throw new InvalidOperationException("Must never execute during discovery.");
    }
}
