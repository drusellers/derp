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


namespace DERP.Host.Runtime.Ui;

public sealed class UiRuntimeRole(bool razorRuntimeCompilationEnabled = false) : IHttpRuntimeRole
{
    public string Key => "ui";
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddRuntimeAdministration();
        services.AddRateLimiter(options =>
        {
            options.OnRejected = async (context, ct) =>
                await Results.Problem(statusCode: 429, title: "Too many email tests",
                    detail: "Wait before sending another test email.", extensions: new Dictionary<string, object?> { ["code"] = "email_test_rate_limited" })
                    .ExecuteAsync(context.HttpContext);
            options.AddPolicy("email-test", context =>
                context.Request.Method == "POST" && string.Equals(context.Request.Query["handler"], "Test", StringComparison.OrdinalIgnoreCase)
                ? System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter("email-test", _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                    { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })
                : System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("email-settings"));
        });
        services.AddScoped<DERP.Web.Pages.OrderFreightForms>();
services.AddLocalDiagnostics(configuration);
services.AddScreenComposition();
services.AddGuidedProcesses();
DERP.Web.UserInterfaceManagement.WorkspaceNavigationServices.AddWorkspaceNavigation(services);
services.AddCustomerScreenWidgets();
services.AddMasterRecordWidgets();
DERP.Web.Widgets.Events.EventUiRegistration.AddEventWidgets(services);
services.AddScoped<DERP.Web.Widgets.Events.EventEngineStatusReader>();
DERP.Web.Widgets.DatabaseAdministration.DatabaseUiRegistration.AddDatabaseWorkspace(services);
DERP.Web.Widgets.Edi.EdiUiRegistration.AddEdiWidgets(services);
DERP.Web.Widgets.Finance.AccountingUiRegistration.AddAccountingWidgets(services);
services.AddReceivablesScreenWidgets();
services.AddSalesScreenWidgets();
services.AddControllersWithViews(options =>
{
    options.Filters.Add<ScreenRenderFilter>();
    options.Filters.Add<ScreenCompositionFilter>();
    options.Conventions.Add(new TraceEndpointConvention());
});
var razorPages = services.AddRazorPages(options =>
{
    options.Conventions.AddFolderApplicationModelConvention("/", model =>
    {
        foreach (var metadata in model.HandlerType.GetCustomAttributes(inherit: true)
            .Where(a => a is ScreenTemplateAttribute or ScreenAttribute))
            model.EndpointMetadata.Add(metadata);
    });
    foreach (var (page, binding) in new (string, ModuleUiFormBinding)[]
    {
        ("/Warehouse/Outbound/Details", new("DERP.WarehouseManagement", DERP.ModuleDeclarations.WarehouseManagementPublicSurface.ConfirmPickOperationId, "Input.Action", DERP.Web.Pages.Warehouse.Outbound.DetailsModel.ConfirmAction)),
        ("/Sales/Orders/Details", new("DERP.SalesOperations", DERP.ModuleDeclarations.SalesOperationsPublicSurface.SubmitOrderWithVersionId, "Input.Action", "Submit")),
        ("/Sales/Orders/Details", new("DERP.SalesOperations", DERP.ModuleDeclarations.SalesOperationsPublicSurface.AddOrderLineId, "handler", "AddLine"))
    })
        options.Conventions.AddPageRouteModelConvention(page, model =>
        {
            foreach (var selector in model.Selectors) selector.EndpointMetadata.Add(binding);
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
    options.Conventions.AddPageRoute("/Administration/Jobs/Schedules/Edit", "/administration/jobs/schedules/new");
    options.Conventions.AddPageRouteModelConvention("/Administration/Jobs/Schedules/Edit", model =>
    {
        foreach (var selector in model.Selectors.Where(s => s.AttributeRouteModel?.Template?.EndsWith("/edit", StringComparison.Ordinal) == true))
        { selector.AttributeRouteModel!.SuppressLinkGeneration = false; selector.AttributeRouteModel.Order = -2; }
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

        if (razorRuntimeCompilationEnabled)
        {
            // Opt into refresh-on-edit for local Razor work; non-Development hosts use compiled views.
#pragma warning disable ASPDEPR003
            razorPages.AddRazorRuntimeCompilation();
#pragma warning restore ASPDEPR003
        }

        services.AddScoped<DERP.Web.Pages.Setup.IDatabaseSchemaQuery, DERP.Web.Pages.Setup.DatabaseSchemaQuery>();
        services.AddScoped<DERP.Abstractions.Modules.IModuleSurfaceProvider, ModuleUiSurfaceProvider>();
        services.AddScoped<PlanningWorkspace>();
        services.AddScoped<OpenWorkQuery>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
// Validate immutable UI definitions/defaults before serving any request.
endpoints.ServiceProvider.GetRequiredService<WidgetRegistry>();
endpoints.ServiceProvider.GetRequiredService<ScreenTabRegistry>();
endpoints.ServiceProvider.GetRequiredService<CodeUiFeatures>();
var processRegistry = endpoints.ServiceProvider.GetRequiredService<DERP.Processes.ProcessRegistry>();
foreach (var widget in endpoints.ServiceProvider.GetServices<WidgetDefinition>())
    if (widget.ProcessKey is { } processKey && processRegistry.Find(processKey) is null)
        throw new InvalidOperationException($"Instructional widget '{widget.Key}' references an unknown process.");


        // Preserve browser bookmarks without forwarding legacy POSTs or generating legacy links.
        endpoints.MapMethods("/events/{**legacyPath}", [HttpMethods.Get, HttpMethods.Head], (HttpContext context) =>
            Results.Redirect(context.Request.PathBase.Add("/administration").Add(context.Request.Path).ToUriComponent()
                + context.Request.QueryString.ToUriComponent(), permanent: true))
            .WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint()).ExcludeFromDescription();
        endpoints.MapMethods("/administration/runtime/jobs/{**legacyPath}", [HttpMethods.Get, HttpMethods.Head], (HttpContext context) =>
        {
            context.Request.Path.StartsWithSegments("/administration/runtime/jobs", out var suffix);
            return Results.Redirect(context.Request.PathBase.Add("/administration/jobs").Add(suffix).ToUriComponent()
                + context.Request.QueryString.ToUriComponent(), permanent: true);
        }).WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint()).ExcludeFromDescription();
        endpoints.MapMethods("/edi/documents", [HttpMethods.Get, HttpMethods.Head], (HttpContext context) =>
            Results.Redirect(context.Request.PathBase.Add("/documentation/edi/x12-document-support").ToUriComponent()
                + context.Request.QueryString.ToUriComponent(), permanent: true))
            .WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint()).ExcludeFromDescription();
        var browser = new DERP.Host.Runtime.Api.RequestOperationOrigin(DERP.Abstractions.Runtime.OperationInterface.Browser);
        endpoints.MapRazorPages().WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint(), browser);
        endpoints.MapControllers().WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint(), browser);
        endpoints.MapScreenLayoutApi();
        endpoints.MapUiCapabilityApi();
    }
}
