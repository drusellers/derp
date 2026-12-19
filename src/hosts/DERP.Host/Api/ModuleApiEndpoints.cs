using DERP.Abstractions.Modules;
using DERP.ModuleManagement;

namespace DERP.Web.Api;

public static class ModuleApiEndpoints
{
    public static IEndpointRouteBuilder MapModuleApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/modules").WithTags("Modules");
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/", async (string? category, string? subsystem, string? search, int? limit, int? offset,
            ModuleQueries queries, CancellationToken ct) => Results.Ok(ApiDocument<ModulePage>.Create(
                await queries.ListModules(new(category, subsystem, search, limit ?? 50, offset ?? 0), ct))))
            .WithName("ListModules").WithSummary("Inspect bounded owner-contributed module definitions; never executes operations.")
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.ModuleManagement", "modules.list"))
            .AsPlatformEndpoint("Authorized code-owned module definition inspection, not business data.");
        api.MapGet("/capabilities", async (string? module, ModuleQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<CapabilityReference>.Create(await queries.GetCapabilityReference(new(module), ct))))
            .WithName("GetCapabilityReference").WithSummary("Export the deterministic, code-owned business-capability reference.")
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.ModuleManagement", DERP.ModuleDeclarations.ModuleManagementModule.CapabilityReferenceOperationId))
            .AsPlatformEndpoint("Authorized capability definition inspection, not readiness or execution authority.");
        api.MapGet("/{key}", async (string key, ModuleQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<ModuleDefinition>.Create(await queries.GetModule(key, ct))))
            .WithName("GetModule").WithSummary("Inspect one module using a stable key or assembly alias.")
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.ModuleManagement", "modules.get"))
            .AsPlatformEndpoint("Authorized module definition inspection.");
        api.MapGet("/{key}/surface", async (string key, ModuleQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<ModuleSurfaceSnapshot>.Create(await queries.GetModuleSurface(key, ct))))
            .WithName("GetModuleSurface").WithSummary("Inspect a module's declared public surface and available host adapters.")
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.ModuleManagement", "modules.surface"))
            .AsPlatformEndpoint("Authorized module surface inspection; UI metadata additionally requires ReadScreenLayouts.");
        api.MapGet("/{key}/operations/{operationId}/schemas", async (string key, string operationId, ModuleQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<ModuleOperationSchemas>.Create(await queries.GetOperationSchemas(new(key, operationId), ct))))
            .WithName("GetModuleOperationSchemas").WithSummary("Inspect registered module operation request/result JSON Schemas; shape is not domain validation.")
            .WithMetadata(new ModuleOperationAdapterMetadata("DERP.ModuleManagement", "modules.schemas"))
            .AsPlatformEndpoint("Authorized registered contract inspection; arbitrary CLR types cannot be selected.");
        return endpoints;
    }
}
