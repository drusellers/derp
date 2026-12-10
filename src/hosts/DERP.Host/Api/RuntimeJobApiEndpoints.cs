using DERP.Abstractions.Modules;
using DERP.RuntimeManagement;
using DERP.Scheduling;

namespace DERP.Web.Api;

public static class RuntimeJobApiEndpoints
{
    public static void MapRuntimeJobApi(this IEndpointRouteBuilder endpoints)
    {
        var runtime = endpoints.MapGroup("/api/runtime").WithTags("Runtime");
        runtime.AddEndpointFilter<OperationHttpFilter>();
        Bind(runtime.MapGet("/instances", async (RuntimeQueries queries, CancellationToken ct, int limit = 50, int offset = 0) =>
            Results.Ok(ApiDocument<RuntimePage>.Create(await queries.List(limit, offset, ct)))), "runtime.instances.list", true);
        Bind(runtime.MapGet("/instances/{id}", async (string id, RuntimeQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<RuntimeInstanceSummary>.Create(await queries.Describe(id, ct)))), "runtime.instances.describe", true);
        Bind(runtime.MapGet("/roles", async (RuntimeQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await queries.Roles(ct)))), "runtime.roles.list", true);
        var jobs = endpoints.MapGroup("/api/jobs").WithTags("Scheduled jobs");
        jobs.AddEndpointFilter<OperationHttpFilter>();
        Bind(jobs.MapGet("/definitions", async (JobCatalog catalog, CancellationToken ct, int limit = 50, int offset = 0) =>
            Results.Ok(ApiDocument<object>.Create(await catalog.List(limit, offset, ct)))), "scheduling.definitions.list");
        Bind(jobs.MapGet("/definitions/{key}", async (string key, JobCatalog catalog, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await catalog.Describe(key, ct)))), "scheduling.definitions.describe");
        Bind(jobs.MapGet("/schedules", async (JobOperations ops, CancellationToken ct, string? jobKey = null, int limit = 50, int offset = 0) =>
            Results.Ok(ApiDocument<object>.Create(await ops.ListSchedules(limit, offset, jobKey, ct)))), "scheduling.schedules.list");
        Bind(jobs.MapGet("/schedules/{id:guid}", async (Guid id, JobOperations ops, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await ops.GetSchedule(id, ct)))), "scheduling.schedules.describe");
        Bind(jobs.MapPost("/schedules", async (SaveJobSchedule request, JobOperations ops, CancellationToken ct) =>
        {
            if (request.ExpectedRevision is not null) throw new ArgumentException("Creation must not supply an expected revision.");
            var saved = await ops.Save(request, ct);
            return Results.Created("/api/jobs/schedules/" + saved.Id, ApiDocument<ScheduleSnapshot>.Create(saved));
        }), "scheduling.schedules.save");
        Bind(jobs.MapPut("/schedules/{id:guid}", async (Guid id, SaveJobSchedule request, JobOperations ops, CancellationToken ct) =>
        {
            if (request.Id != id || request.ExpectedRevision is null) throw new ArgumentException("Use the route identity and expected revision.");
            return Results.Ok(ApiDocument<ScheduleSnapshot>.Create(await ops.Save(request, ct)));
        }), "scheduling.schedules.save");
        Bind(jobs.MapPost("/schedules/{id:guid}/pause", async (Guid id, ControlJobSchedule request, JobOperations ops, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Schedule identity must match.");
            return Results.Ok(ApiDocument<ScheduleSnapshot>.Create(await ops.Pause(request, ct)));
        }), "scheduling.schedules.pause");
        Bind(jobs.MapPost("/schedules/{id:guid}/resume", async (Guid id, ControlJobSchedule request, JobOperations ops, CancellationToken ct) =>
        {
            if (request.Id != id) throw new ArgumentException("Schedule identity must match.");
            return Results.Ok(ApiDocument<ScheduleSnapshot>.Create(await ops.Resume(request, ct)));
        }), "scheduling.schedules.resume");
        Bind(jobs.MapPost("/schedules/{id:guid}/run", async (Guid id, RunJobSchedule request, JobOperations ops, CancellationToken ct) =>
        {
            if (request.ScheduleId != id) throw new ArgumentException("Schedule identity must match.");
            var receipt = await ops.Run(request, ct);
            return Results.Accepted("/api/jobs/executions/" + receipt.ExecutionId, ApiDocument<JobRunReceipt>.Create(receipt));
        }), "scheduling.schedules.run");
        Bind(jobs.MapGet("/executions", async (JobOperations ops, CancellationToken ct, Guid? scheduleId = null, int limit = 50, int offset = 0) =>
            Results.Ok(ApiDocument<object>.Create(await ops.ListExecutions(limit, offset, scheduleId, ct)))), "scheduling.executions.list");
        Bind(jobs.MapGet("/executions/{id:guid}", async (Guid id, JobOperations ops, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await ops.GetExecution(id, ct)))), "scheduling.executions.describe");
    }
    private static void Bind(RouteHandlerBuilder endpoint, string operation, bool runtime = false) =>
        endpoint.WithMetadata(new ModuleOperationAdapterMetadata(runtime ? "DERP.RuntimeManagement" : "DERP.Scheduling", operation))
            .AsPlatformEndpoint("Authorized platform administration; never executes jobs inside an HTTP request.");
}
