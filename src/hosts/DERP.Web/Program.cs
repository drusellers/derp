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

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);

/////////////////////////////////////
// 
// Configuration
builder.Configuration.Sources.Clear();
builder.Configuration
    .AddYamlFile("appsettings.yaml", optional: false, reloadOnChange: true)
    .AddYamlFile($"appsettings.{builder.Environment.EnvironmentName}.yaml", optional: true, reloadOnChange: true);

// Resolve the database connection using host overrides before loading database settings.
// Final precedence remains YAML -> database -> environment -> command line.
var databaseBootstrap = new ConfigurationBuilder()
    .AddConfiguration(builder.Configuration)
    .AddEnvironmentVariables()
    .AddCommandLine(args)
    .Build();
using var databaseBootstrapLifetime = databaseBootstrap as IDisposable;
builder.Configuration
    .AddDerpDatabaseConfiguration(options =>
    {
        options.ConnectionString = databaseBootstrap.GetConnectionString("Derp");
        options.EnvironmentName = builder.Environment.EnvironmentName;
        options.Optional = true;
        options.ReloadOnChange = true;
    })
    .AddEnvironmentVariables()
    .AddCommandLine(args);

/////////////////////////////////////
// 
// Logging
var logLevelSwitches = new DerpLogLevelSwitches();
builder.Services.AddSingleton(logLevelSwitches);
builder.Host.UseSerilog((context, loggerConfiguration) =>
    SerilogConfiguration.Configure(loggerConfiguration, context.Configuration, context.HostingEnvironment, logLevelSwitches));

builder.Services.AddDerpEmail(builder.Configuration);
builder.Services.AddSingleton(new DERP.EdiIntegration.LegacyCatalog(
    Path.Combine(builder.Environment.ContentRootPath, "App_Data", "edi")));
builder.Services.AddScoped(_ => DERP.Web.Reference.X12ReferenceCatalog.LoadFile(
    Path.Combine(builder.Environment.ContentRootPath, "Reference", "edi-x12.yaml")));
builder.Services.AddScoped<EmailSettingsOperations>();
builder.Services.AddScoped<DERP.OrderToCash.SalesPostingSettingsOperations>();
builder.Services.AddScoped<DERP.ProcureToPay.PurchaseInvoiceChargesSettingsOperations>();
builder.Services.AddScoped<DERP.ProcureToPay.PurchasePostingSettingsOperations>();
builder.Services.AddScoped<DERP.OrderToCash.TaxSettingsOperations>();
builder.Services.AddScoped<DERP.OrderToCash.FreightSettingsOperations>();
builder.Services.AddScoped<DERP.OrderToCash.FedExSettingsOperations>();
builder.Services.AddScoped<DERP.Web.Pages.OrderFreightForms>();
builder.Services.AddSingleton<DERP.OrderToCash.IFreightProvider, DERP.OrderToCash.SimulatedFreightProvider>();
builder.Services.AddScoped<DERP.Llm.LlmSettingsOperations>();
builder.Services.AddScoped<DERP.Llm.LlmStore>();
builder.Services.AddScoped<DERP.Llm.LlmCatalogOperations>();
builder.Services.AddScoped<DERP.Llm.LlmCatalogQuery>();
builder.Services.AddScoped<DERP.Llm.LlmApprovalOperations>();
builder.Services.AddScoped<DERP.Llm.LlmProfileOperations>();
builder.Services.AddHttpClient("LlmCatalog", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddSingleton(sp => new DERP.Llm.LlmModelCatalog(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("LlmCatalog"), sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHttpClient<DERP.Llm.LlmHealthCheck>(client => client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(DERP.Llm.LlmHttpTransport.CreateHandler)
    .RemoveAllLoggers();
builder.Services.AddProblemDetails();
builder.Services.AddLocalDiagnostics(databaseBootstrap);
builder.Services.AddScreenComposition();
builder.Services.AddGuidedProcesses();
DERP.Web.UserInterfaceManagement.WorkspaceNavigationServices.AddWorkspaceNavigation(builder.Services);
builder.Services.AddCustomerScreenWidgets();
builder.Services.AddMasterRecordWidgets();
DERP.Web.Widgets.Events.EventUiRegistration.AddEventWidgets(builder.Services);
DERP.Web.Widgets.Finance.AccountingUiRegistration.AddAccountingWidgets(builder.Services);
builder.Services.AddReceivablesScreenWidgets();
builder.Services.AddSalesScreenWidgets();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSingleton<ResourceCatalog>();
builder.Services.AddScoped<DERP.Web.Pages.Setup.IDatabaseSchemaQuery, DERP.Web.Pages.Setup.DatabaseSchemaQuery>();
builder.Services.AddScoped<DERP.Abstractions.Modules.IModuleSurfaceProvider, ModuleUiSurfaceProvider>();
builder.Services.AddScoped<DERP.Abstractions.Modules.IModuleSurfaceProvider, ModuleHttpSurfaceProvider>();
// Keep malformed/missing JSON and query values as 400s in Development too.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.SessionMode = ModelContextProtocol.AspNetCore.HttpServerSessionMode.Stateless)
    .WithTools<DERP.Web.Mcp.PayablesTools>()
    .WithTools<DERP.Web.Mcp.UiCapabilityTools>()
    .WithTools<DERP.Web.Mcp.ModuleTools>()
    .WithTools<DERP.Web.Mcp.EventTools>();
builder.Services.AddScoped<PlanningWorkspace>();
builder.Services.AddScoped<OpenWorkQuery>();
builder.Services.AddScoped<DERP.FunctionalDesign.FunctionalDesignOperations>();
builder.Services.AddDerpOnboarding();
builder.Services.AddGeneralLedgerOnboarding();
builder.Services.AddSingleton(sp => new LocalCompanyBinding(
    Guid.TryParse(databaseBootstrap["DERP_ONBOARDING_COMPANY_ID"], out var companyId) ? companyId : Guid.Empty,
    sp.GetRequiredService<NpgsqlDataSource>()));
builder.Services.AddSingleton<IOnboardingDatabaseBinding>(sp => sp.GetRequiredService<LocalCompanyBinding>());
builder.Services.AddScoped<IOnboardingCompanyAuthorizer, LocalOnboardingAuthorizer>();
builder.Services.AddScoped<IOnboardingReferenceValidator, GlOnboardingReferences>();
builder.Services.AddScoped<IOnboardingReferenceValidator, GlAccountingPeriodReferences>();
builder.Services.AddScoped<IOnboardingReferenceValidator, FunctionalDesignOnboardingReferences>();
builder.Services.AddScoped<IOnboardingReferenceValidator, FunctionalDesignReceiptReferences>();
builder.Services.AddScoped<DERP.Tax.ITaxProvider>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    return DERP.Tax.StubTaxProvider.FromJson(config[DERP.Tax.StubTaxOptions.RatesKey],
        config.GetValue(DERP.Tax.StubTaxOptions.ShippingKey, true), config[DERP.Tax.StubTaxOptions.ExemptionsKey]);
});
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<ScreenRenderFilter>();
    options.Filters.Add<ScreenCompositionFilter>();
    options.Conventions.Add(new TraceEndpointConvention());
});
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AddFolderApplicationModelConvention("/", model =>
    {
        foreach (var metadata in model.HandlerType.GetCustomAttributes(inherit: true)
            .Where(a => a is ScreenTemplateAttribute or ScreenAttribute))
            model.EndpointMetadata.Add(metadata);
    });
    foreach (var folder in new[] { "/MasterData", "/Finance/Accounts", "/Finance/Journals", "/Warehouse/Warehouses" })
        options.Conventions.AddFolderApplicationModelConvention(folder, model =>
            model.Filters.Add(new MasterOperationExceptionFilter()));
    options.Conventions.AddFolderApplicationModelConvention("/Edi", model =>
        model.Filters.Add(new DERP.Web.Pages.Edi.EdiAuthorizationFilter()));
    // Keep existing ERD bookmarks working, while generating links under Database reference.
    foreach (var (page, legacy) in new[]
    {
        ("/Setup/Erd", "/documentation/erd/{assemblyName?}"),
        ("/Setup/Erd/Tables", "/documentation/erd/tables"),
        ("/Setup/Erd/Table", "/documentation/erd/tables/{tableName}")
    })
    {
        options.Conventions.AddPageRoute(page, legacy);
        options.Conventions.AddPageRouteModelConvention(page, model =>
        {
            foreach (var selector in model.Selectors.Where(s =>
                s.AttributeRouteModel?.Template?.Contains("documentation/database/", StringComparison.Ordinal) == true))
            {
                selector.AttributeRouteModel!.SuppressLinkGeneration = false;
                selector.AttributeRouteModel.Order = -2;
            }
        });
    }
    // Bare entry routes retain first/recommended lesson and default graph behavior.
    // Required identity segments on the primary routes make generated detail links canonical.
    options.Conventions.AddPageRoute("/Processes/Details", "/processes/{processKey}");
    options.Conventions.AddPageRoute("/Setup/DecisionGraphs", "/setup/decision-graphs");
    foreach (var page in new[] { "/Processes/Details", "/Setup/DecisionGraphs" })
        options.Conventions.AddPageRouteModelConvention(page, model =>
        {
            foreach (var selector in model.Selectors.Where(s =>
                s.AttributeRouteModel?.Template?.Contains("/steps/", StringComparison.Ordinal) == true ||
                s.AttributeRouteModel?.Template?.Contains("{operation}", StringComparison.Ordinal) == true))
            {
                selector.AttributeRouteModel!.SuppressLinkGeneration = false;
                selector.AttributeRouteModel.Order = -2;
            }
        });
    options.Conventions.AddPageRoute("/Finance/Accounts/Edit", "/finance/accounts/new");
    options.Conventions.AddPageRoute("/MasterData/Customers/Edit", "/master-data/customers/new");
    options.Conventions.AddPageRouteModelConvention("/MasterData/Customers/Edit", model =>
    {
        foreach (var selector in model.Selectors.Where(s => s.AttributeRouteModel?.Template?.EndsWith("/{id:guid}/edit", StringComparison.Ordinal) == true))
        {
            selector.AttributeRouteModel!.SuppressLinkGeneration = false;
            selector.AttributeRouteModel.Order = -2; // Prefer existing-record maintenance over the /new creation alias.
        }
    });
    options.Conventions.AddPageRoute("/MasterData/Customers/Layout", "/master-data/customers/{id:guid}/detail/layout");
    options.Conventions.AddPageRouteModelConvention("/MasterData/Customers/Layout", model =>
    {
        foreach (var selector in model.Selectors.Where(s => s.AttributeRouteModel?.Template == "master-data/customers/{id:guid}/layout"
            || s.AttributeRouteModel?.Template == "/master-data/customers/{id:guid}/layout"))
        {
            selector.AttributeRouteModel!.SuppressLinkGeneration = false;
            selector.AttributeRouteModel.Order = -2; // Generate the canonical layout URL, retaining the old alias for existing forms.
        }
    });
    options.Conventions.AddPageRoute("/MasterData/Vendors/Edit", "/master-data/vendors/new");
    options.Conventions.AddPageRoute("/MasterData/Items/Edit", "/master-data/items/new");
    options.Conventions.AddPageRoute("/Warehouse/Warehouses/Edit", "/warehouse/warehouses/new");
    options.Conventions.AddPageRouteModelConvention("/Warehouse/Warehouses/Edit", model =>
    {
        foreach (var selector in model.Selectors.Where(s => s.AttributeRouteModel?.Template?.EndsWith("/new", StringComparison.Ordinal) == true))
            selector.AttributeRouteModel!.Order = 1; // Prefer the ID route for existing facilities, not /new?id=… .
    });
    // Run after all /new aliases: AddPageRoute suppresses the original selector's link generation.
    foreach (var page in new[] { "/MasterData/Vendors/Edit", "/MasterData/Items/Edit", "/Warehouse/Warehouses/Edit" })
        options.Conventions.AddPageRouteModelConvention(page, model =>
        {
            foreach (var selector in model.Selectors.Where(s => s.AttributeRouteModel?.Template?.EndsWith("/{id:guid}/edit", StringComparison.Ordinal) == true))
            {
                selector.AttributeRouteModel!.SuppressLinkGeneration = false;
                selector.AttributeRouteModel.Order = -2;
            }
        });
});
// Deliberate local dev/test identity. No login or production authorization is implied.
builder.Services.AddScoped<DERP.Abstractions.Events.IEventResourceVisibility, DERP.EventManagement.TrustedLocalEventResourceVisibility>();
builder.Services.AddScoped<DevWebActor>();
builder.Services.AddSingleton<DevWorkflowAuthorizer>();
// Background handler scopes resolve only the explicit consumer principal, never the initiating browser user.
builder.Services.AddScoped<ICurrentActor>(sp => sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal
    is { } principal ? principal : sp.GetRequiredService<DevWebActor>());
builder.Services.AddScoped<IOperationAuthorizer>(sp => sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal
    is { } principal ? principal : sp.GetRequiredService<DevWorkflowAuthorizer>());
var eventWorkerOptions = DERP.ApplicationComposition.EventHostConfiguration.WorkerOptions(builder.Configuration);
builder.Services.AddSingleton(eventWorkerOptions);
if (builder.Configuration.GetValue<bool>("Events:Worker:Enabled"))
    builder.Services.AddHostedService<DERP.EventManagement.EventWorkerHostedService>();
builder.Services.AddSingleton(sp => NpgsqlDataSource.Create(
    sp.GetRequiredService<IConfiguration>().GetConnectionString("Derp") ?? string.Empty));
builder.Services.AddScoped<WebBusinessOperations>();
DERP.ApplicationComposition.ApplicationServiceRegistration.AddDerpBusinessData(builder.Services, options =>
    options.ConnectionString = builder.Configuration.GetConnectionString("Derp") ?? string.Empty);
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("Process is running."), tags: ["live"])
    .AddCheck<PostgresHealthCheck>("postgresql", failureStatus: HealthStatus.Unhealthy, tags: ["ready"], timeout: TimeSpan.FromSeconds(5));

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

builder.Services.AddOptions<DerpDataOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ConnectionString = configuration.GetConnectionString("Derp") ?? string.Empty;
    })
    .Validate(options => !string.IsNullOrWhiteSpace(options.ConnectionString), "ConnectionStrings:Derp must be configured.")
    .ValidateOnStart();

// ###################################################################
//
// Configure the HTTP request pipeline.
var app = builder.Build();
// Validate immutable UI definitions/defaults before serving any request.
app.Services.GetRequiredService<WidgetRegistry>();
app.Services.GetRequiredService<ScreenTabRegistry>();
app.Services.GetRequiredService<CodeUiFeatures>();
var processRegistry = app.Services.GetRequiredService<DERP.Processes.ProcessRegistry>();
foreach (var widget in app.Services.GetServices<WidgetDefinition>())
    if (widget.ProcessKey is { } processKey && processRegistry.Find(processKey) is null)
        throw new InvalidOperationException($"Instructional widget '{widget.Key}' references an unknown process.");

app.UseSerilogRequestLogging(options =>
{
    options.GetLevel = SerilogConfiguration.GetRequestLogLevel;
});

app.UseWhen(context => IsMachineRequest(context.Request.Path), api =>
{
    api.UseExceptionHandler();
    api.UseStatusCodePages(async statusCodeContext =>
    {
        var httpContext = statusCodeContext.HttpContext;
        await Results.Problem(
                statusCode: httpContext.Response.StatusCode,
                title: "The request could not be completed.")
            .ExecuteAsync(httpContext);
    });
});
app.UseWhen(context => !IsMachineRequest(context.Request.Path), views =>
{
    views.UseExceptionHandler("/error");
    views.UseStatusCodePagesWithReExecute("/error", "?statusCode={0}");
});

app.MapHealthChecks("/livez", CreateHealthCheckOptions(check => check.Tags.Contains("live")));
app.MapHealthChecks("/health/live", CreateHealthCheckOptions(check => check.Tags.Contains("live")));
app.MapHealthChecks("/readyz", CreateHealthCheckOptions(check => check.Tags.Contains("ready")));
app.MapHealthChecks("/health/ready", CreateHealthCheckOptions(check => check.Tags.Contains("ready")));
app.MapHealthChecks("/healthz", CreateHealthCheckOptions(_ => true));
app.MapHealthChecks("/health", CreateHealthCheckOptions(_ => true));

// MCP is trusted-local dev tooling, not browser-cookie authority. Reject rebinding and browser requests.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/mcp"))
    {
        var host = context.Request.Host.Host.Trim('[', ']');
        if (!app.Environment.IsDevelopment()
            || host is not ("localhost" or "127.0.0.1" or "::1")
            || context.Connection.RemoteIpAddress is { } ip && !global::System.Net.IPAddress.IsLoopback(ip)
            || context.Request.Headers.ContainsKey("Origin") || context.Request.Headers.ContainsKey("Sec-Fetch-Site"))
        {
            await Results.Problem(statusCode: 403, title: "MCP is available only to trusted local non-browser clients in Development.").ExecuteAsync(context);
            return;
        }
        context.Response.Headers.CacheControl = "no-store";
    }
    await next();
});
app.UseRouting();
app.UseMiddleware<DERP.Web.UserInterfaceManagement.ScreenExecutionMiddleware>();
app.UseStaticFiles();
app.MapRazorPages();
app.MapControllers();
app.MapDerpApi();
app.MapScreenLayoutApi();
app.MapUiCapabilityApi();
app.MapModuleApi();
app.MapEventApi();
app.MapPlanningApi();
app.MapWarehouseApi();
app.MapWarehouseExecutionApi();
app.MapOrderApprovalApi();
app.MapSalesTaxApi();
app.MapFunctionalDesignApi();
app.MapOnboardingApi();
app.MapPurchaseProposalApi();
app.MapPayablesApi();
app.MapGlApi();
app.MapDerpSystemEndpoints();
if (app.Environment.IsDevelopment()) app.MapMcp("/mcp");

app.Run();
Log.CloseAndFlush();

static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool> predicate) => new()
{
    Predicate = predicate,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
};

static bool IsMachineRequest(PathString path) =>
    path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/health")
    || path == "/livez" || path == "/readyz" || path == "/healthz";

public partial class Program;
