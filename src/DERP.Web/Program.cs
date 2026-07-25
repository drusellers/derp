using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Configuration;
using DERP.Data;
using DERP.Web.Api;
using DERP.Web.Health;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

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

var app = builder.Build();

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

app.Run();

static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool> predicate) => new()
{
    Predicate = predicate,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
};

public partial class Program;
