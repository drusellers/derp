using System.Security.Claims;
using System.Threading.RateLimiting;
using DERP.IAM;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;

namespace DERP.Web.Authentication;
public static class BrowserAuthentication
{
    public const string Scheme = "DERP.Local";
    public const string SessionClaim = "derp:session";
    internal static readonly object Unavailable = new();

    public static void Add(IServiceCollection services)
    {
        services.AddLocalAuthentication();
        services.AddHttpContextAccessor();
        services.AddScoped<RequestIdentity>();
        services.AddScoped<AuthenticatedWorkbenchAuthorizer>();
        services.AddScoped<DERP.Abstractions.ICurrentUser>(sp => sp.GetRequiredService<RequestIdentity>());
        services.AddAuthentication(Scheme).AddCookie(Scheme, options =>
        {
            options.Cookie.Name = "DERP.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.LoginPath = "/authentication/login";
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.Events.OnValidatePrincipal = async context =>
            {
                if (AuthRequestGate.HealthPath(context.Request.Path)) { context.RejectPrincipal(); return; }
                try
                {
                    var reference = context.Principal?.FindFirstValue(SessionClaim);
                    var person = reference is null ? null
                        : await context.HttpContext.RequestServices.GetRequiredService<IamAuthentication>().Validate(reference, context.HttpContext.RequestAborted);
                    if (person is null) { context.RejectPrincipal(); return; }
                    context.ReplacePrincipal(Principal(person, reference!));
                }
                catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException)
                {
                    context.RejectPrincipal();
                    context.HttpContext.Items[Unavailable] = true;
                }
            };
            options.Events.OnRedirectToLogin = context => AuthRequestGate.Problem(context.HttpContext, 401, "login_required", "Login is required.");
            options.Events.OnRedirectToAccessDenied = context => AuthRequestGate.Problem(context.HttpContext, 403, "access_denied", "Access is denied.");
        });
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Method == "POST" && (context.Request.Path == "/authentication/login" || context.Request.Path == "/authentication/setup")
                    ? RateLimitPartition.GetFixedWindowLimiter(context.Request.Path + ":" + context.Connection.RemoteIpAddress,
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = context.Request.Path == "/authentication/setup" ? 5 : 10,
                            Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true })
                    : RateLimitPartition.GetNoLimiter("other"));
            options.OnRejected = (context, ct) => new ValueTask(AuthRequestGate.Problem(context.HttpContext, 429,
                context.HttpContext.Request.Path.StartsWithSegments("/authentication") ? "authentication_rate_limited" : "email_test_rate_limited",
                "Too many requests. Wait before retrying."));
        });
        services.AddHealthChecks().AddCheck<AuthenticationReadiness>("authentication-setup", tags: ["ready"]);
    }
    public static ClaimsPrincipal Principal(AuthenticatedPerson person, string reference) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, person.UserId.ToString("D")), new Claim(ClaimTypes.Name, person.UserName),
         new Claim("derp:display", person.DisplayName), new Claim(SessionClaim, reference)], Scheme));
}

public sealed class AuthenticationReadiness(IEngineAuthenticationState state) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try { return await state.State(ct) == EngineAuthenticationState.Ready ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Authentication initialization requires operator action."); }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException)
        { return HealthCheckResult.Unhealthy("Authentication storage unavailable."); }
    }
}
