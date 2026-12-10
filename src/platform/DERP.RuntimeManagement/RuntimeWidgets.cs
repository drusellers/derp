using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.RuntimeManagement;

public interface IRuntimeWorkspaceContext;
public sealed class RuntimeInstancesWidget(RuntimeQueries queries) : IWidgetLoader<IRuntimeWorkspaceContext,RuntimePage>
{
    public Task<RuntimePage> LoadAsync(IRuntimeWorkspaceContext context,CancellationToken ct) => queries.List(100,0,ct);
}
public static class RuntimeWidgets
{
    public static IServiceCollection AddRuntimeWidgets(this IServiceCollection services)
    {
        services.AddScoped<RuntimeInstancesWidget>();
        services.AddSingleton(WidgetDefinition.Create<IRuntimeWorkspaceContext,RuntimePage,RuntimeInstancesWidget>(
            "runtime.instances","Runtime instances","DERP.RuntimeManagement","/Views/Runtime/_Instances.cshtml",
            "runtime.instances.read",["main"],_ => Guid.Empty,"runtime",usage:WidgetUsageDefinition.Display));
        services.AddSingleton(new UiFeature("runtime",true)); return services;
    }
}
