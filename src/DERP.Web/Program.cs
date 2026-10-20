using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Configuration;
using DERP.Data;
using DERP.Web.Api;
using DERP.Web.Health;
using DERP.Web.Logging;
using DERP.Web.System;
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
    .AddYamlFile($"appsettings.{builder.Environment.EnvironmentName}.yaml", optional: true, reloadOnChange: true)
    .AddDerpDatabaseConfiguration(options =>
    {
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

builder.Services.AddProblemDetails();
builder.Services.AddDerpDataCore();
builder.Services.AddDerpConfiguration((serviceProvider, options) =>
{
    var configuration = serviceProvider.GetRequiredService<IConfiguration>();
    options.ConnectionString = configuration.GetConnectionString("Derp") ?? string.Empty;
});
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

app.UseSerilogRequestLogging(options =>
{
    options.GetLevel = SerilogConfiguration.GetRequestLogLevel;
});

app.UseExceptionHandler();
app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    await Results.Problem(
            statusCode: httpContext.Response.StatusCode,
            title: "The request could not be completed.")
        .ExecuteAsync(httpContext);
});

app.MapHealthChecks("/livez", CreateHealthCheckOptions(check => check.Tags.Contains("live")));
app.MapHealthChecks("/health/live", CreateHealthCheckOptions(check => check.Tags.Contains("live")));
app.MapHealthChecks("/readyz", CreateHealthCheckOptions(check => check.Tags.Contains("ready")));
app.MapHealthChecks("/health/ready", CreateHealthCheckOptions(check => check.Tags.Contains("ready")));
app.MapHealthChecks("/healthz", CreateHealthCheckOptions(_ => true));
app.MapHealthChecks("/health", CreateHealthCheckOptions(_ => true));

app.MapDerpApi();
app.MapDerpSystemEndpoints();

app.Run();
Log.CloseAndFlush();

static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool> predicate) => new()
{
    Predicate = predicate,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
};

public partial class Program;
