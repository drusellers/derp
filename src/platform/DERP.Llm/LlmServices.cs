using DERP.Data;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Llm;

public static class LlmServices
{
    public static IServiceCollection AddDerpLlm(this IServiceCollection services, Action<DerpDataOptions> configure) =>
        services.AddDerpDbContext<LlmDbContext>(configure);
}
