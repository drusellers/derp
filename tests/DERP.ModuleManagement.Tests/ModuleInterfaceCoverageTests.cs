using DERP.Abstractions;
using DERP.Abstractions.Modules;

namespace DERP.ModuleManagement.Tests;

public sealed class ModuleInterfaceCoverageTests
{
    [Test]
    public async Task Verified_evidence_declared_only_and_unavailable_interfaces_have_distinct_states()
    {
        var id = new BusinessCapabilityId("test.adjust");
        var first = Operation("test.adjust", id,
            new(ModuleInterface.Http, InterfaceExpectation.Required), new(ModuleInterface.Cli, InterfaceExpectation.Required),
            new(ModuleInterface.Ui, InterfaceExpectation.Required), new(ModuleInterface.Mcp, InterfaceExpectation.Excluded, "No MCP mutations."));
        var second = Operation("test.preview", id,
            new(ModuleInterface.Http, InterfaceExpectation.Required), new(ModuleInterface.Ui, InterfaceExpectation.NotApplicable, "Background-only preview."));
        var registry = Registry([first, second], [Surface("declared-cli", "cli", first.Id)]);
        var provider = new Provider(new([
            Surface("verified-http", "http", first.Id) with { BindingVerified = true },
            Surface("partial-http", "http", second.Id) with { BindingVerified = true, CoverageLimit = "Subset of inputs only." },
            Surface("navigation", "ui", first.Id) with { Executable = false, Invocation = null, Origin = "programmatic" }
        ], ["ui:denied"]) { AssessedInterfaces = [ModuleInterface.Http, ModuleInterface.Cli, ModuleInterface.Ui] });
        var snapshot = await new ModuleQueries(registry, new Authorizer(), [provider]).GetModuleSurface("test");
        var matrix = snapshot.InterfaceCoverage!;
        ModuleInterfaceCoverageRow Row(ModuleOperationDefinition operation, ModuleInterface channel) =>
            matrix.Rows.Single(r => r.OperationId == operation.Id && r.Interface == channel);

        Assert.That(matrix.Totals, Is.EqualTo(new ModuleInterfaceCoverageTotals(4, 3, 1, 1, 1, 1)));
        Assert.That(Row(first, ModuleInterface.Http).VerifiedSurfaceIds, Is.EqualTo(new[] { "verified-http" }));
        Assert.That(Row(first, ModuleInterface.Cli).State, Is.EqualTo(InterfaceCoverageState.Missing));
        Assert.That(Row(first, ModuleInterface.Cli).DeclaredSurfaceIds, Is.EqualTo(new[] { "declared-cli" }));
        Assert.That(Row(first, ModuleInterface.Ui).State, Is.EqualTo(InterfaceCoverageState.Unassessed));
        Assert.That(Row(first, ModuleInterface.Ui).VerifiedSurfaceIds, Is.Empty);
        Assert.That(Row(first, ModuleInterface.Mcp).State, Is.EqualTo(InterfaceCoverageState.Excluded));
        Assert.That(Row(first, ModuleInterface.Mcp).Reason, Is.EqualTo("No MCP mutations."));
        Assert.That(Row(second, ModuleInterface.Http).State, Is.EqualTo(InterfaceCoverageState.Partial));
        Assert.That(Row(second, ModuleInterface.Http).Reason, Is.EqualTo("Subset of inputs only."));
        Assert.That(Row(second, ModuleInterface.Ui).State, Is.EqualTo(InterfaceCoverageState.NotApplicable));
        Assert.That(Row(second, ModuleInterface.Cli).State, Is.EqualTo(InterfaceCoverageState.Unassessed));
        Assert.That(snapshot.Surfaces.All(s => s.BusinessCapabilityId == id), Is.True);
        Assert.That(matrix.Rows.All(r => r.BusinessCapabilityId == id && r.ModuleKey == "test"), Is.True);
    }

    [Test]
    public void Policy_requires_exception_reasons_and_unique_channels_and_static_evidence_cannot_claim_verification()
    {
        var id = new BusinessCapabilityId("test.adjust");
        Assert.Throws<ArgumentException>(() => Registry([Operation("test.adjust", id,
            new ModuleInterfaceExpectation(ModuleInterface.Ui, InterfaceExpectation.Excluded))]));
        Assert.Throws<ArgumentException>(() => Registry([Operation("test.adjust", id,
            new(ModuleInterface.Ui, InterfaceExpectation.Required), new(ModuleInterface.Ui, InterfaceExpectation.Required))]));
        Assert.Throws<ArgumentException>(() => Registry([Operation("test.adjust", id)],
            [Surface("fake", "http", "test.adjust") with { BindingVerified = true }]));
    }

    private static ModuleRegistry Registry(IReadOnlyList<ModuleOperationDefinition> operations, ModuleSurfaceContribution[]? surfaces = null) =>
        new([new TestModule(new("test", "DERP.Test", "Test", "Test module", "platform")
        {
            Operations = operations,
            BusinessCapabilities = [new(new("test.adjust"), "Adjust", "Test capability.")]
        })], surfaces);

    private static ModuleOperationDefinition Operation(string key, BusinessCapabilityId id, params ModuleInterfaceExpectation[] expectations) =>
        new(key, key, "Test operation.", ModuleOperationKind.Command, typeof(string), typeof(string), [])
        { BusinessCapabilityId = id, InterfaceExpectations = expectations };

    private static ModuleSurfaceContribution Surface(string id, string channel, string operation) =>
        new("DERP.Test", "operation", id, id, channel, id, true, [], operation) { Origin = "transport" };

    private sealed record TestModule(ModuleDefinition Definition) : IModule;
    private sealed class Provider(ModuleSurfaceSet set) : IModuleSurfaceProvider
    {
        public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default) => Task.FromResult(set);
    }
    private sealed class Authorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation == ModuleQueries.ReadPermission);
    }
}
