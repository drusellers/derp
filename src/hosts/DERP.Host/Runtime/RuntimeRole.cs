namespace DERP.Host.Runtime;

public interface IRuntimeRole
{
    string Key { get; }
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}

public interface IHttpRuntimeRole : IRuntimeRole
{
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
