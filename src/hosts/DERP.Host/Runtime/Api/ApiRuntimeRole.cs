using DERP.Abstractions.Runtime;
using DERP.Web.Api;
using DERP.Web.Operations;

namespace DERP.Host.Runtime.Api;

public sealed class ApiRuntimeRole : IHttpRuntimeRole
{
    public string Key => "api";
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenApi(options => options.ShouldInclude = description =>
            !description.ActionDescriptor.EndpointMetadata.OfType<UiRuntimeEndpoint>().Any());
        services.AddScoped<DERP.Abstractions.Modules.IModuleSurfaceProvider, DERP.Web.Mcp.ModuleMcpSurfaceProvider>();
        var mcp = services.AddMcpServer()
            .WithHttpTransport(options => options.SessionMode = ModelContextProtocol.AspNetCore.HttpServerSessionMode.Stateless)
            .WithTools<DERP.Web.Mcp.PayablesTools>()
            .WithTools<DERP.Web.Mcp.ModuleTools>()
            .WithTools<DERP.Web.Mcp.EventTools>();
        // UI metadata/resolution tools require the UI role's registries; never activate rendering for API-only hosting.
        if (services.Any(s => s.ServiceType == typeof(RuntimeOptions) &&
            s.ImplementationInstance is RuntimeOptions o && o.Roles.Contains("ui")))
            mcp.WithTools<DERP.Web.Mcp.UiCapabilityTools>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapDerpApi();
        endpoints.MapRuntimeJobApi();
        endpoints.MapDatabaseAdministrationApi();
        endpoints.MapModuleApi();
        endpoints.MapEventApi();
        endpoints.MapEdiApi();
        endpoints.MapPlanningApi();
        endpoints.MapWarehouseApi();
        endpoints.MapWarehouseExecutionApi();
        endpoints.MapOrderApprovalApi();
        endpoints.MapSalesTaxApi();
        endpoints.MapFunctionalDesignApi();
        endpoints.MapOnboardingApi();
        endpoints.MapPurchaseProposalApi();
        endpoints.MapPayablesApi();
        endpoints.MapGlApi();
        endpoints.MapDerpSystemEndpoints();
        endpoints.MapOpenApi();
        if (endpoints.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
            endpoints.MapMcp("/mcp").WithMetadata(new RequestOperationOrigin(OperationInterface.Mcp));
    }
}

/// <summary>Marks browser-only adapters so API documentation does not publish them.</summary>
public sealed class UiRuntimeEndpoint;

/// <summary>Classifies an explicitly registered web adapter, not its URL or its operation identity.</summary>
internal sealed record RequestOperationOrigin(OperationInterface Interface);
