using System.Diagnostics;
using DERP.Abstractions.Modules;
using DERP.Abstractions.Runtime;
using DERP.ApplicationComposition;
using DERP.ModuleManagement;

namespace DERP.ModuleManagement.Tests;

public sealed class OperationExecutionTests
{
    private static readonly ModuleRegistry Registry = DerpModules.CreateRegistry();
    private static readonly ModuleDefinition Sales = Registry.Get("sales-operations");
    private static readonly ModuleOperationDefinition Submit = Sales.Operations.Single(o => o.Id == "sales-operations.sales-accounting.submit-order");
    private static readonly ModuleOperationDefinition Unadopted = Sales.Operations.First(o => o.BusinessCapabilityId is null);

    [Test]
    public async Task Sibling_flows_are_isolated_and_failure_restores_the_outer_operation()
    {
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Http, OperationHost.Server);
        using var operation = OperationExecution.BeginOperation(Sales.QualifiedKey, Submit);
        var outer = OperationExecution.Current;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var nested = Task.Run(async () =>
        {
            using var child = OperationExecution.BeginOperation(Sales.QualifiedKey, Unadopted);
            entered.SetResult();
            await release.Task;
            Assert.That(OperationExecution.Current.OperationId, Is.EqualTo(Unadopted.Id));
            Assert.That(OperationExecution.Current.CapabilityId, Is.Null);
            Assert.That(OperationExecution.Current.Interface, Is.EqualTo(OperationInterface.Http));
            throw new InvalidOperationException("test failure");
        });
        await entered.Task;
        var sibling = await Task.Run(() => OperationExecution.Current);
        release.SetResult();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await nested);
        Assert.That(sibling, Is.EqualTo(outer));
        Assert.That(OperationExecution.Current, Is.EqualTo(outer));
    }

    [TestCase(OperationInterface.Event, "event")]
    [TestCase(OperationInterface.ScheduledJob, "scheduled-job")]
    public void Background_origin_discards_the_initiating_operation(OperationInterface background, string tag)
    {
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Browser, OperationHost.Server);
        using var operation = OperationExecution.BeginOperation(Sales.QualifiedKey, Submit);
        using (OperationExecution.BeginOrigin(background, OperationHost.Server))
        {
            using var activity = new Activity("tag-test");
            OperationExecution.Current.ApplyTags(activity);
            Assert.That(activity.GetTagItem("derp.interface"), Is.EqualTo(tag));
            Assert.That(activity.GetTagItem("derp.operation.id"), Is.EqualTo("unknown"));
            Assert.That(activity.GetTagItem("derp.capability.id"), Is.EqualTo("unknown"));
            using var child = OperationExecution.BeginOperation(Sales.QualifiedKey, Submit);
            Assert.That(OperationExecution.Current.Interface, Is.EqualTo(background));
        }
        Assert.That(OperationExecution.Current.Interface, Is.EqualTo(OperationInterface.Browser));
        Assert.That(OperationExecution.Current.OperationId, Is.EqualTo(Submit.Id));
    }

    [Test]
    public async Task An_escaped_continuation_does_not_keep_a_closed_origin_or_operation()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<OperationAttribution> escaped;
        using (OperationExecution.BeginOrigin(OperationInterface.Cli, OperationHost.Cli))
        using (OperationExecution.BeginOperation(Sales.QualifiedKey, Submit))
        {
            escaped = Task.Run(async () =>
            {
                await release.Task;
                return OperationExecution.Current;
            });
        }
        release.SetResult();
        Assert.That(await escaped, Is.EqualTo(new OperationAttribution(null, null, null, OperationInterface.Unknown, OperationHost.Unknown)));
    }

    [Test]
    public void Operation_activities_are_nested_and_describe_only_code_owned_identity()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OperationExecution.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Cli, OperationHost.Cli);
        using var operation = OperationExecution.BeginOperation(Sales.QualifiedKey, Submit);
        var parent = Activity.Current!;
        Assert.That(parent.GetTagItem("derp.capability.id"), Is.EqualTo(Submit.BusinessCapabilityId!.Value));
        Assert.That(parent.GetTagItem("derp.operation.id"), Is.EqualTo(Submit.Id));
        Assert.That(parent.GetTagItem("derp.interface"), Is.EqualTo("cli"));
        Assert.That(parent.GetTagItem("derp.host"), Is.EqualTo("cli"));
        using (OperationExecution.BeginOperation(Sales.QualifiedKey, Unadopted))
        {
            Assert.That(Activity.Current!.ParentId, Is.EqualTo(parent.Id));
            Assert.That(Activity.Current!.GetTagItem("derp.capability.id"), Is.EqualTo("unknown"));
        }
        Assert.That(Activity.Current, Is.SameAs(parent));
    }
}
