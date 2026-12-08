using DERP.Processes;
using DERP.Web.Pages;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Processes;

public static class GuidedProcessServices
{
    public static IServiceCollection AddGuidedProcesses(this IServiceCollection services)
    {
        services.AddSingleton(new ProcessRegistry([ProcessMap.OrderToCash, ProcessMap.ProcureToPay, ProcessMap.ExpenseBills, ProcessMap.ReturnToRefund]));
        services.AddScoped(s =>
        {
            var configuration = s.GetRequiredService<IConfiguration>();
            var mode = Enum.TryParse<LearningMode>(configuration["Processes:LearningMode"], true, out var parsed)
                && Enum.IsDefined(parsed) ? parsed : LearningMode.Assisted;
            return new ProcessPresentation(configuration.GetValue<bool>("Processes:Enabled"), mode);
        });
        services.AddScoped(typeof(ProcessEvaluator<>));
        services.AddScoped<IGuidedProcess<SalesProcessContext>, SalesGuidedProcess>();
        services.AddScoped<IGuidedProcess<PurchasingProcessContext>, PurchasingGuidedProcess>();
        services.AddScoped<IProcessWizardSource, SalesWizardSource>();
        services.AddScoped<IProcessWizardSource, PurchasingWizardSource>();
        services.AddScoped<ProcessWizard>();
        services.AddScoped<IUiFeatureAvailability, ProcessUiFeatures>();
        services.AddProcessInstructionalWidgets();
        return services;
    }
}

// Presentation only. Business commands do not depend on this feature availability service.
public sealed class ProcessUiFeatures(CodeUiFeatures code, ProcessPresentation presentation) : IUiFeatureAvailability
{
    public bool IsEnabled(string key) => key == "processes" ? presentation.Visible : code.IsEnabled(key);
}
