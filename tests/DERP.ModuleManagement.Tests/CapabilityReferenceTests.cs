using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Modules;
using DERP.ApplicationComposition;

namespace DERP.ModuleManagement.Tests;

public sealed class CapabilityReferenceTests
{
    [Test]
    public async Task Reference_is_deterministic_and_matches_registered_capabilities_operations_permissions_and_events()
    {
        var registry = DerpModules.CreateRegistry();
        var queries = new ModuleQueries(registry, new Authorizer(true));
        var reversed = new ModuleQueries(new(DerpModules.CreateDefinitions().Reverse()), new Authorizer(true));
        var reference = await queries.GetCapabilityReference(new());
        Assert.That(JsonSerializer.Serialize(reference), Is.EqualTo(JsonSerializer.Serialize(await reversed.GetCapabilityReference(new()))));
        Assert.That(reference.Capabilities.Select(c => c.Capability.Id), Is.EqualTo(registry.BusinessCapabilities.Select(c => c.Capability.Id)));
        Assert.That(reference.Modules.Select(m => m.ModuleKey), Is.EqualTo(registry.All.Select(m => m.QualifiedKey).Order(StringComparer.Ordinal)));
        foreach (var entry in reference.Capabilities)
        {
            var registered = registry.GetBusinessCapability(entry.Capability.Id);
            Assert.That(entry.ModuleKey, Is.EqualTo(registered.ModuleKey));
            Assert.That(entry.Operations.Select(o => o.OperationId), Is.EqualTo(registered.Operations.Select(o => o.Id)));
            foreach (var (projection, operation) in entry.Operations.Zip(registered.Operations))
            {
                Assert.That(projection.Permissions.Select(p => p.Id), Is.EqualTo(operation.Permissions.Order(StringComparer.Ordinal)));
                Assert.That(projection.Events, Is.EquivalentTo(operation.EventReferences));
            }
        }

        var gl = await queries.GetCapabilityReference(new("DERP.GL"));
        Assert.That(gl.Modules.Single().ModuleKey, Is.EqualTo("fms.general-ledger"));
        Assert.That(gl.Modules.Single().UnadoptedOperations, Is.GreaterThan(0));
        Assert.That(gl.Capabilities.Single(c => c.Capability.Id.Value == "fms.general-ledger.journal-maintenance.post").Operations.Single().Events,
            Is.EqualTo(new[] { new ModuleOperationEventReference("derp.fms.gl.journal-posted.v1") }));
        Assert.That(gl.Capabilities.Single(c => c.Capability.Id.Value == "fms.general-ledger.gl-reports.trial-balance").Operations.Single().Events, Is.Empty);
        Assert.That(JsonSerializer.Serialize((await queries.GetModuleSurface("general-ledger")).CapabilityReference), Is.EqualTo(JsonSerializer.Serialize(gl)));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await new ModuleQueries(registry, new Authorizer(false)).GetCapabilityReference(new("missing")));
        Assert.ThrowsAsync<KeyNotFoundException>(async () => await queries.GetCapabilityReference(new("missing")));
    }

    [TestCase("unknown", null)]
    [TestCase("published", "not-a-subscription")]
    [TestCase("consumed", null)]
    [TestCase("duplicate", null)]
    public void Operation_events_must_be_unique_and_match_the_owners_exact_declaration(string eventType, string? subscription)
    {
        var id = new BusinessCapabilityId("test.work");
        var operation = new ModuleOperationDefinition("test.operation", "Test", "Perform work", ModuleOperationKind.Command,
            typeof(string), typeof(string), [])
        {
            BusinessCapabilityId = id,
            EventReferences = eventType == "duplicate" ? [new("published"), new("published")] : [new(eventType, subscription)]
        };
        var definition = new ModuleDefinition("test", "DERP.Test", "Test", "Test module", "platform")
        {
            BusinessCapabilities = [new(id, "Work", "Test work")],
            Operations = [operation],
            Events = [new("published", true), new("consumed", false, "tests.subscriber")]
        };
        Assert.That(Assert.Throws<ArgumentException>(() => new ModuleRegistry([new TestModule(definition)]))!.Message,
            Does.Contain("event declaration"));
    }

    private sealed record TestModule(ModuleDefinition Definition) : IModule;
    private sealed class Authorizer(bool allowed) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Assert.That(operation, Is.EqualTo(ModuleQueries.ReadPermission));
            return Task.FromResult(allowed);
        }
    }
}
