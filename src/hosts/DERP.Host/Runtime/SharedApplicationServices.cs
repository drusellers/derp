using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Configuration;
using DERP.Email;
using DERP.Abstractions;
using DERP.Web.Development;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.MasterRecords;
using DERP.Web.Widgets.Receivables;
using DERP.Web.Widgets.Sales;
using DERP.Data;
using DERP.GL;
using DERP.Onboarding;
using DERP.Abstractions.Onboarding;
using DERP.Web.Onboarding;
using LocalCompanyBinding = DERP.Web.Onboarding.LocalCompanyBinding;
using DERP.Customers;
using DERP.Vendors;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Stock;
using DERP.Sales;
using DERP.Receivables;
using DERP.Purchasing;
using DERP.Payables;
using DERP.Web.Processes;
using Npgsql;
using DERP.Web.Api;
using DERP.Web.Health;
using DERP.Web.Logging;
using DERP.Web.Operations;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;

using DERP.Abstractions.Runtime;

namespace DERP.Host.Runtime;

public static class SharedApplicationServices
{
    private sealed class NoDatabaseAdministration(IOperationAuthorizer inner) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            operation.StartsWith("database.", StringComparison.Ordinal)
                ? Task.FromResult(false) : inner.IsAllowed(operation, resourceId, ct);
    }

    public static void Add(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment, RuntimeOptions runtime)
    {
        services.AddRuntimeTelemetry(configuration);
        var applicationName = PostgresApplicationName.ForRoles(runtime.Roles);
        static string Connection(IConfiguration config, string name) => PostgresApplicationName.Apply(config.GetConnectionString("Derp"), name);
        var hasRequestRole = runtime.Roles.Contains("ui") || runtime.Roles.Contains("api");
        services.AddSingleton(runtime);
        services.AddSingleton<IRuntimeContext, RuntimeContext>();
        var heartbeatSeconds = configuration.GetValue("Runtime:HeartbeatSeconds", 15);
        var unavailableSeconds = configuration.GetValue("Runtime:UnavailableAfterSeconds", 60);
        var shutdownSeconds = configuration.GetValue("Runtime:ShutdownSeconds", 30);
        if (heartbeatSeconds is < 1 or > 300 || unavailableSeconds < heartbeatSeconds * 2 || unavailableSeconds > 3600
            || shutdownSeconds is < 1 or > 120) throw new ArgumentException("Invalid runtime heartbeat/shutdown bounds.");
        services.AddSingleton(new DERP.RuntimeManagement.RuntimeHeartbeatOptions
        { Interval = TimeSpan.FromSeconds(heartbeatSeconds), UnavailableAfter = TimeSpan.FromSeconds(unavailableSeconds) });
        services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(shutdownSeconds));
        services.AddHostedService<RuntimeHeartbeatService>();
services.AddOptions<DerpDataOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ConnectionString = Connection(configuration, applicationName);
    })
    .Validate(options => !string.IsNullOrWhiteSpace(options.ConnectionString), "ConnectionStrings:Derp must be configured.")
    .ValidateOnStart();


services.AddDerpEmail(configuration);
services.AddSingleton(new DERP.EdiIntegration.LegacyCatalog(
    Path.Combine(environment.ContentRootPath, "App_Data", "edi")));
services.AddScoped(_ => DERP.Web.Reference.X12ReferenceCatalog.LoadFile(
    Path.Combine(environment.ContentRootPath, "Reference", "edi-x12.yaml")));
services.AddScoped<EmailSettingsOperations>();
services.AddScoped<DERP.OrderToCash.SalesPostingSettingsOperations>();
services.AddScoped<DERP.ProcureToPay.PurchaseInvoiceChargesSettingsOperations>();
services.AddScoped<DERP.ProcureToPay.PurchasePostingSettingsOperations>();
services.AddScoped<DERP.OrderToCash.TaxSettingsOperations>();
services.AddScoped<DERP.OrderToCash.FreightSettingsOperations>();
services.AddScoped<DERP.OrderToCash.FedExSettingsOperations>();
services.AddSingleton<DERP.OrderToCash.IFreightProvider, DERP.OrderToCash.SimulatedFreightProvider>();
services.AddScoped<DERP.Llm.LlmSettingsOperations>();
services.AddScoped<DERP.Llm.LlmStore>();
services.AddScoped<DERP.Llm.LlmCatalogOperations>();
services.AddScoped<DERP.Llm.LlmCatalogQuery>();
services.AddScoped<DERP.Llm.LlmApprovalOperations>();
services.AddScoped<DERP.Llm.LlmProfileOperations>();
services.AddHttpClient("LlmCatalog", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
services.AddSingleton(sp => new DERP.Llm.LlmModelCatalog(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("LlmCatalog"), sp.GetRequiredService<TimeProvider>()));
services.AddHttpClient<DERP.Llm.LlmHealthCheck>(client => client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(DERP.Llm.LlmHttpTransport.CreateHandler)
    .RemoveAllLoggers();
services.AddScoped<DERP.FunctionalDesign.FunctionalDesignOperations>();
services.AddDerpOnboarding();
services.AddGeneralLedgerOnboarding();
services.AddSingleton(sp => new LocalCompanyBinding(
    Guid.TryParse(configuration["DERP_ONBOARDING_COMPANY_ID"], out var companyId) ? companyId : Guid.Empty,
    sp.GetRequiredService<NpgsqlDataSource>()));
services.AddSingleton<IOnboardingDatabaseBinding>(sp => sp.GetRequiredService<LocalCompanyBinding>());
services.AddScoped<IOnboardingCompanyAuthorizer, LocalOnboardingAuthorizer>();
services.AddScoped<IOnboardingReferenceValidator, GlOnboardingReferences>();
services.AddScoped<IOnboardingReferenceValidator, GlAccountingPeriodReferences>();
services.AddScoped<IOnboardingReferenceValidator, FunctionalDesignOnboardingReferences>();
services.AddScoped<IOnboardingReferenceValidator, FunctionalDesignReceiptReferences>();
services.AddScoped<DERP.Tax.ITaxProvider>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    return DERP.Tax.StubTaxProvider.FromJson(config[DERP.Tax.StubTaxOptions.RatesKey],
        config.GetValue(DERP.Tax.StubTaxOptions.ShippingKey, true), config[DERP.Tax.StubTaxOptions.ExemptionsKey]);
});
// IAM verifies browser identity; business permission policy remains a local workbench policy.
services.AddScoped<DERP.Abstractions.Events.IEventResourceVisibility, DERP.EventManagement.TrustedLocalEventResourceVisibility>();

// Execution identity is established before resolving business services; initiating labels never confer grants.
services.AddSingleton(runtime.Roles.Contains("scheduler")
    ? DERP.Scheduling.JobWorkerOptions.Read(configuration) : new DERP.Scheduling.JobWorkerOptions());
services.AddSingleton<DERP.Host.Runtime.Scheduling.JobExecutionScopes>();
services.AddScoped<ICurrentActor>(sp => sp.GetRequiredService<DERP.Scheduling.JobExecutionIdentity>().Principal
    is { } jobPrincipal ? jobPrincipal : sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal
    is { } principal ? principal : hasRequestRole ? sp.GetRequiredService<DERP.Web.Authentication.RequestIdentity>() : sp.GetRequiredService<DERP.EventManagement.EventWorkerPrincipal>());
services.AddScoped<IOperationAuthorizer>(sp =>
{
    IOperationAuthorizer? execution = sp.GetRequiredService<DERP.Scheduling.JobExecutionIdentity>().Principal;
    execution ??= sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal;
    if (execution is not null) return new NoDatabaseAdministration(execution);
    return hasRequestRole
        ? sp.GetRequiredService<DERP.Web.Authentication.AuthenticatedWorkbenchAuthorizer>()
        : new NoDatabaseAdministration(sp.GetRequiredService<DERP.EventManagement.EventWorkerPrincipal>());
});
var eventWorkerOptions = runtime.Roles.Contains("events")
    ? DERP.ApplicationComposition.EventHostConfiguration.WorkerOptions(configuration) : new DERP.EventManagement.EventWorkerOptions();
services.AddSingleton(eventWorkerOptions);
services.AddSingleton(sp => NpgsqlDataSource.Create(
    Connection(sp.GetRequiredService<IConfiguration>(), applicationName)));
services.AddScoped<WebBusinessOperations>();
DERP.ApplicationComposition.ApplicationServiceRegistration.AddDerpBusinessData(services, options =>
{
    options.ConnectionString = Connection(configuration, applicationName);
    if (!hasRequestRole) options.EnableRetryOnFailure = false; // Background operation/lease transactions own retries.
});
services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("Process is running."), tags: ["live"])
    .AddCheck<PostgresHealthCheck>("postgresql", failureStatus: HealthStatus.Unhealthy, tags: ["ready"], timeout: TimeSpan.FromSeconds(5))
    .AddCheck<RuntimeSchemaHealthCheck>("runtime-schema", failureStatus: HealthStatus.Unhealthy, tags: ["ready"], timeout: TimeSpan.FromSeconds(5));


    }
}
