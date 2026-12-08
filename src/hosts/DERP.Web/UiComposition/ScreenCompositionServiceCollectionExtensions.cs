namespace DERP.Web.UiComposition;

public static class ScreenCompositionServiceCollectionExtensions
{
    public static IServiceCollection AddScreenComposition(this IServiceCollection services)
    {
        services.AddSingleton<CodeUiFeatures>();
        services.AddScoped<IUiFeatureAvailability>(s => s.GetRequiredService<CodeUiFeatures>());
        services.AddScoped<RequestDataLoader>();
        services.AddSingleton<WidgetRegistry>();
        services.AddSingleton<ScreenRegistry>();
        services.AddSingleton<ScreenTabRegistry>();
        services.AddScoped<ScreenTabSelector>();
        services.AddScoped<ScreenComposer>();
        services.AddSingleton<DERP.UI.IScreenLayoutCatalog, ScreenLayoutCatalog>();
        services.AddScoped<DERP.UI.ScreenLayoutStore>();
        services.AddSingleton<ScreenLayoutCache>();
        services.AddHttpContextAccessor();
        services.AddScoped<ScreenLayoutResolver>();
        return services;
    }
}
