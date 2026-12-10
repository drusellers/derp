using System.Net;
using System.Security.Claims;
using DERP.Abstractions;
using DERP.IAM;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

/// <summary>Explicit test-only authenticated identity/state. Real authentication tests do not install this adapter.</summary>
internal sealed class FixtureAuthentication : ICurrentUser, IEngineAuthenticationState, IStartupFilter
{
    public const string ActorId = "5bd05843-2ee2-4e03-b1fa-96fca1e181bc";
    string ICurrentActor.ActorId => ActorId;
    public Guid? UserId => Guid.Parse(ActorId);
    public string UserName => "test-user";
    public string DisplayName => "Authenticated test user";
    public bool IsAuthenticated => true;
    public Task<EngineAuthenticationState> State(CancellationToken ct = default) => Task.FromResult(EngineAuthenticationState.Ready);
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, continuation) =>
        {
            context.Connection.RemoteIpAddress ??= IPAddress.Loopback;
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, ActorId), new Claim(ClaimTypes.Name, UserName)], "explicit-test"));
            return continuation(context);
        });
        next(app);
    };
    public static void Add(IServiceCollection services)
    {
        services.AddSingleton<FixtureAuthentication>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<FixtureAuthentication>());
        services.AddScoped<IEngineAuthenticationState>(sp => sp.GetRequiredService<FixtureAuthentication>());
        services.AddSingleton<IStartupFilter>(sp => sp.GetRequiredService<FixtureAuthentication>());
        services.AddScoped<ICurrentActor>(sp => sp.GetRequiredService<DERP.Scheduling.JobExecutionIdentity>().Principal
            is { } job ? job : sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal
            is { } events ? events : sp.GetRequiredService<FixtureAuthentication>());
        services.AddScoped<IOperationAuthorizer>(sp => sp.GetRequiredService<DERP.Scheduling.JobExecutionIdentity>().Principal
            is { } job ? job : sp.GetRequiredService<DERP.EventManagement.EventExecutionIdentity>().Principal
            is { } events ? events : new DERP.Web.Development.DevWorkflowAuthorizer());
    }
}
