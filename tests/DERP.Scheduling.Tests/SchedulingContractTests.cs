using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Modules;
using DERP.Abstractions.Scheduling;
using DERP.Scheduling;
using Microsoft.Extensions.Configuration;

namespace DERP.Scheduling.Tests;

public sealed class SchedulingContractTests
{
    private static JobDefinition Definition => new()
    {
        Key = "test.inspect", Module = "test", Name = "Inspect", Description = "Read-only test job.",
        AllowsGlobalExecution = true, DefaultCron = "0 0/15 * * * ?"
    };
    private static JobRegistry Registry(params JobDefinition[] definitions) => new(
        [new ModuleDefinition("test", "DERP.Scheduling.Tests", "Test", "Scheduling tests.", "platform")
        { ScheduledJobs = ScheduledJobs.Define(jobs => { foreach (var d in definitions) jobs.Register<TestJob>(d); }) }]);
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => (string?)x.Value)).Build();

    [Test]
    public void Owner_contributions_are_typed_unique_and_immutable()
    {
        var grants = new[] { "ReadPlanning" };
        var registry = Registry(Definition with { RequiredOperations = grants });
        grants[0] = "WriteEverything";
        Assert.That(registry.Get("test.inspect").JobType, Is.EqualTo(typeof(TestJob)));
        Assert.That(registry.Definitions.Single().RequiredOperations, Is.EqualTo(new[] { "ReadPlanning" }));
        Assert.That(registry.ParameterSchema("test.inspect").ValueKind, Is.EqualTo(JsonValueKind.Object));
        Assert.Throws<ArgumentException>(() => Registry(Definition, Definition));
        Assert.Throws<ArgumentException>(() => Registry(Definition with { Module = "another" }));
        Assert.Throws<ArgumentException>(() => Registry(Definition with { ParameterType = typeof(string) }));
        Assert.Throws<KeyNotFoundException>(() => registry.Get("user-supplied.executable"));
    }

    [TestCase("not a cron", "UTC")]
    [TestCase("0 0 6 * * ?", "No/SuchZone")]
    public void Invalid_schedule_expressions_are_rejected(string cron, string zone) =>
        Assert.Throws<ArgumentException>(() => ScheduleValidation.Validate(cron, zone, JobMisfirePolicy.Skip));

    [Test]
    public void Valid_Quartz_cron_time_zones_and_explicit_misfire_policy_are_supported()
    {
        ScheduleValidation.Validate("0 0/15 * * * ?", "UTC", JobMisfirePolicy.Skip);
        ScheduleValidation.Validate("0 0 6 * * ?", "America/Chicago", JobMisfirePolicy.FireOnce);
        Assert.Throws<ArgumentException>(() => ScheduleValidation.Validate("0 0 6 * * ?", "UTC", (JobMisfirePolicy)99));
        Assert.Throws<ArgumentException>(() => Registry(Definition with { DefaultCron = "invalid" }));
    }

    [TestCase("[]")] [TestCase("null")] [TestCase("{\"unexpected\":1}")] [TestCase("{\"x\":1,\"x\":2}")]
    public void Parameter_contract_is_bounded_and_strict(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Throws<ArgumentException>(() => Registry(Definition).ValidateParameters("test.inspect", document.RootElement));
    }

    [Test]
    public void Large_parameters_and_results_are_not_retained()
    {
        using var large = JsonDocument.Parse(JsonSerializer.Serialize(new { note = new string('x', 17000) }));
        Assert.Throws<ArgumentException>(() => JobParameters.RequireObject(large.RootElement));
        Assert.Throws<ArgumentException>(() => Context().RecordResult(large.RootElement));
    }

    [Test]
    public async Task Features_and_worker_grants_fail_closed_and_company_is_explicit()
    {
        var definition = Definition with { RequiredFeatures = ["planning-check"], RequiredOperations = ["ReadPlanning"] };
        var registry = Registry(definition);
        var binding = new CompanyBinding();
        var options = JobWorkerOptions.Read(Config(("Scheduling:Worker:AllowedOperations:0", "scheduling.workers.run")));
        var principal = new JobWorkerPrincipal(options);
        var unavailable = new JobAvailability(registry, Config(), binding);
        Assert.That(unavailable.IsFeatureEnabled("unknown"), Is.False);
        Assert.ThrowsAsync<InvalidOperationException>(() => unavailable.Require(definition, null, principal, true, default));
        var available = new JobAvailability(registry, Config(("Scheduling:Features:planning-check", "true")), binding);
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => available.Require(definition, null, principal, true, default));
        Assert.ThrowsAsync<ArgumentException>(() => available.Require(definition, Guid.Empty, new Allow(), false, default));
        await available.Require(definition, null, new Allow(), true, default);
        Assert.That(binding.Seen, Has.Count.EqualTo(2));
        Assert.That(binding.Seen.All(company => company is null), Is.True);
        Assert.ThrowsAsync<ArgumentException>(() => available.Require(definition with { AllowsGlobalExecution = false }, null, new Allow(), true, default));
    }

    [Test]
    public async Task Service_identity_never_inherits_the_initiating_user_and_scope_is_single_use()
    {
        var options = JobWorkerOptions.Read(Config());
        var principal = new JobWorkerPrincipal(options);
        Assert.That(await principal.IsAllowed("ReadPlanning", Guid.NewGuid()), Is.False);
        var identity = new JobExecutionIdentity();
        var context = Context();
        identity.Establish(principal, context);
        Assert.That(identity.Principal!.ActorId, Is.EqualTo("scheduler-system").And.Not.EqualTo(context.RequestedBy));
        Assert.That(identity.CompanyId, Is.Null);
        Assert.That(identity.ExecutionId, Is.EqualTo(context.ExecutionId));
        Assert.Throws<InvalidOperationException>(() => identity.Establish(principal, context));
        Assert.Throws<ArgumentException>(() => JobWorkerOptions.Read(Config(("Scheduling:Worker:AllowedOperations:0", "*"))));
    }

    private static JobExecutionContext Context() => new()
    {
        ExecutionId = Guid.NewGuid(), ScheduleId = new(Guid.NewGuid()), JobKey = "test.inspect",
        RuntimeInstanceId = "test-instance", RequestedBy = "admin-user", TriggerType = JobTriggerType.Manual,
        ScheduledAt = DateTimeOffset.UtcNow, TimeZoneId = "UTC", CompanyId = null,
        Parameters = JsonSerializer.SerializeToElement(new { })
    };

    public sealed class TestJob : IScheduledJob
    {
        public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken) => Task.CompletedTask;
    }
    private sealed class CompanyBinding : IJobCompanyBinding
    {
        public List<Guid?> Seen { get; } = [];
        public Task RequireCompatible(Guid? companyId, CancellationToken cancellationToken) { Seen.Add(companyId); return Task.CompletedTask; }
    }
    private sealed class Allow : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
