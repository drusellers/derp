using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Configuration;
using DERP.Email;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.Host.Runtime.Api;
using DERP.Web.Development;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.MasterRecords;
using DERP.Web.Widgets.Receivables;
using DERP.Web.Widgets.Sales;
using DERP.Data;
using DERP.Development;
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

var arguments = DERP.Host.Runtime.RuntimeArguments.Parse(args);
var builder = WebApplication.CreateBuilder(arguments.ConfigurationArgs);
var worktree = builder.Environment.IsDevelopment()
    ? DevelopmentWorktree.Discover(builder.Environment.ContentRootPath) ?? DevelopmentWorktree.Discover(AppContext.BaseDirectory)
    : null;
var configurationFiles = DERP.Host.Runtime.RuntimeConfiguration.Configure(builder.Configuration, builder.Environment, arguments.ConfigurationArgs,
    arguments.Roles, startup =>
    {
        builder.Services.AddSingleton(DERP.Web.Authentication.DatabaseOperatorGrants.Read(startup));
        builder.Services.AddSingleton(new DERP.DatabaseAdministration.DatabaseMonitoringOptions(
            startup.GetConnectionString("DerpMonitoring"), startup.GetValue<bool>("DatabaseAdministration:EnableQueryText")));
    }, worktree);
var runtime = DERP.Host.Runtime.RuntimeOptions.Read(builder.Configuration, builder.Environment.EnvironmentName, arguments.Roles);

// Only the Generic Host is built for background-only deployments: no web server or public listener.
if (!runtime.RequiresHttp)
{
    var background = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = arguments.ConfigurationArgs,
        EnvironmentName = builder.Environment.EnvironmentName,
        ContentRootPath = builder.Environment.ContentRootPath
    });
    background.Configuration.Sources.Clear();
    background.Configuration.AddConfiguration(builder.Configuration);
    DERP.Host.Runtime.RuntimeConfiguration.AddFileProviderLifetime(background.Services, configurationFiles);
    var switches = new DerpLogLevelSwitches();
    background.Services.AddSingleton(switches);
    background.Services.AddSerilog((_, logger) =>
        SerilogConfiguration.Configure(logger, background.Configuration, background.Environment, switches));
    DERP.Host.Runtime.SharedApplicationServices.Add(background.Services, background.Configuration, background.Environment, runtime);
    new DERP.Host.Runtime.RuntimeComposer(runtime).ConfigureServices(background.Services, background.Configuration);
    await background.Build().RunAsync();
    await Log.CloseAndFlushAsync();
    return;
}

DERP.Host.Runtime.RuntimeConfiguration.AddFileProviderLifetime(builder.Services, configurationFiles);

var operationalOnly = !runtime.Roles.Contains("ui") && !runtime.Roles.Contains("api");
if (operationalOnly)
    builder.WebHost.UseUrls(builder.Configuration["Runtime:OperationalHttp:Urls"] ?? "http://127.0.0.1:9090");
var worktreeHttp = worktree is null ? null : new WorktreeHttp(worktree,
    DevelopmentPorts.Resolve(worktree, builder.Configuration, operationalOnly));
worktreeHttp?.Configure(builder.WebHost);

/////////////////////////////////////
// 
// Logging
var logLevelSwitches = new DerpLogLevelSwitches();
builder.Services.AddSingleton(logLevelSwitches);
builder.Host.UseSerilog((context, loggerConfiguration) =>
    SerilogConfiguration.Configure(loggerConfiguration, context.Configuration, context.HostingEnvironment, logLevelSwitches));

DERP.Host.Runtime.SharedApplicationServices.Add(builder.Services, builder.Configuration, builder.Environment, runtime);
var composer = new DERP.Host.Runtime.RuntimeComposer(runtime);
composer.ConfigureServices(builder.Services, builder.Configuration);

// ###################################################################
//
// Configure the HTTP request pipeline.
var app = builder.Build();

app.UseSerilogRequestLogging(o => o.GetLevel = SerilogConfiguration.GetRequestLogLevel);
app.UseWhen(context => !runtime.Roles.Contains("ui") || IsMachineRequest(context.Request.Path), api =>
{
    api.UseExceptionHandler(errors => errors.Run(context =>
        DERP.Web.Authentication.AuthRequestGate.Problem(context, 500, "request_failed", "The request could not be completed.")));
    api.UseStatusCodePages(async status =>
        await Results.Problem(statusCode: status.HttpContext.Response.StatusCode,
            title: "The request could not be completed.").ExecuteAsync(status.HttpContext));
});
if (runtime.Roles.Contains("ui"))
{
    app.UseWhen(context => !IsMachineRequest(context.Request.Path), views =>
    {
        views.UseExceptionHandler("/error");
        views.UseStatusCodePagesWithReExecute("/error", "?statusCode={0}");
    });
}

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
            || context.Connection.RemoteIpAddress is not { } ip || !global::System.Net.IPAddress.IsLoopback(ip)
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
if (runtime.Roles.Contains("ui")) app.UseStaticFiles();
if (runtime.Roles.Contains("ui") || runtime.Roles.Contains("api"))
{
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseMiddleware<DERP.Web.Authentication.AuthRequestGate>();
}
app.Use(async (context, next) =>
{
    var origin = context.GetEndpoint()?.Metadata.GetMetadata<RequestOperationOrigin>();
    using var execution = OperationExecution.BeginOrigin(origin?.Interface ?? OperationInterface.Unknown, OperationHost.Server);
    await next(context);
});
if (runtime.Roles.Contains("ui"))
    app.UseMiddleware<DERP.Web.UserInterfaceManagement.ScreenExecutionMiddleware>();
composer.MapEndpoints(app);
worktreeHttp?.ReportWhenStarted(app);

app.Run();
Log.CloseAndFlush();

static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool> predicate) => new()
{
    Predicate = predicate,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
};

static bool IsMachineRequest(PathString path) =>
    path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/openapi") || path.StartsWithSegments("/health")
    || path == "/livez" || path == "/readyz" || path == "/healthz";

public partial class Program;
