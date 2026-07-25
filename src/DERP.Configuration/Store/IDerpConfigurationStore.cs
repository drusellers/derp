namespace DERP.Configuration;

public interface IDerpConfigurationStore
{
    Task SetAsync(DerpConfigurationValue value, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, string? environmentName = null, CancellationToken cancellationToken = default);
}
