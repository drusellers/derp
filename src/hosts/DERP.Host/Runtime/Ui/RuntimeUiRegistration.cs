using DERP.RuntimeManagement;
using DERP.Scheduling;
using DERP.UserInterfaceManagement;

namespace DERP.Host.Runtime.Ui;

public static class RuntimeUiRegistration
{
    public static void AddRuntimeAdministration(this IServiceCollection services)
    {
        services.AddSchedulingWidgets(); services.AddRuntimeWidgets();
        foreach (var screen in new[] { "runtime.administration", "scheduling.schedules", "scheduling.executions" })
            services.AddSingleton(new ScreenDefinition(screen,["main"]));
    }
}
