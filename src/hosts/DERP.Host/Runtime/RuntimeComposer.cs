using DERP.Abstractions.Modules;
using Microsoft.AspNetCore.DataProtection;
using DERP.Host.Runtime.Api;
using DERP.Host.Runtime.Events;
using DERP.Host.Runtime.Ui;

namespace DERP.Host.Runtime;

public sealed class RuntimeComposer(RuntimeOptions options)
{
    private readonly IRuntimeRole[] roles = [new UiRuntimeRole(options.RazorRuntimeCompilationEnabled), new ApiRuntimeRole(), new EventsRuntimeRole(), new Scheduling.SchedulerRuntimeRole(DERP.Data.PostgresApplicationName.ForRoles(options.Roles))];

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        foreach (var role in roles.Where(r => options.Roles.Contains(r.Key)))
            role.ConfigureServices(services, configuration);
        if (options.Roles.Contains("ui") || options.Roles.Contains("api"))
        {
            services.AddProblemDetails();
            DERP.Web.Authentication.BrowserAuthentication.Add(services);
            var protection = services.AddDataProtection().SetApplicationName("DERP");
            if (configuration["Runtime:DataProtection:KeyPath"] is { Length: > 0 } keyPath)
                protection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
            services.AddAntiforgery(o => o.HeaderName = "X-CSRF-TOKEN");
            services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
            services.AddEndpointsApiExplorer();
            services.AddSingleton<DERP.Web.Api.ResourceCatalog>();
            services.AddScoped<IModuleSurfaceProvider, DERP.Web.Api.ModuleHttpSurfaceProvider>();
            services.AddSingleton<IModuleSurfaceProvider>(new UnavailableRoleSurfaces(options));
            services.ConfigureHttpJsonOptions(o =>
            {
                o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                o.SerializerOptions.DictionaryKeyPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
            });
        }
        else if (options.RequiresHttp) services.AddProblemDetails();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        foreach (var role in roles.OfType<IHttpRuntimeRole>().Where(r => options.Roles.Contains(r.Key)))
            role.MapEndpoints(endpoints);
        if (options.Roles.Contains("ui") || options.Roles.Contains("api"))
            DERP.Web.Api.AntiforgeryEndpoints.MapDerpAntiforgery(endpoints);
    }

    private sealed class UnavailableRoleSurfaces(RuntimeOptions runtime) : IModuleSurfaceProvider
    {
        public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default) =>
            Task.FromResult(new ModuleSurfaceSet([], new[] { "ui", "api" }.Where(r => !runtime.Roles.Contains(r))
                .Concat(runtime.Roles.Contains("api") ? [] : new[] { "http:api-role-disabled", "mcp:api-role-disabled" }).ToArray()));
    }
}
