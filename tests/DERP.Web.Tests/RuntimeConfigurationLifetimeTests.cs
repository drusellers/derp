using DERP.Host.Runtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace DERP.Web.Tests;

public sealed class RuntimeConfigurationLifetimeTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task Yaml_watchers_use_a_host_owned_file_provider(bool fallback)
    {
        var root = Path.Combine(Path.GetTempPath(), "derp-config-lifetime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        PhysicalFileProvider? files = null;
        try
        {
            if (!fallback) await File.WriteAllTextAsync(Path.Combine(root, "appsettings.yaml"), "Runtime:\n  Roles: api\n");
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root });
            builder.WebHost.UseTestServer();
            var configurationFiles = RuntimeConfiguration.Configure(builder.Configuration, builder.Environment, ["--ConnectionStrings:Derp="]);
            RuntimeConfiguration.AddFileProviderLifetime(builder.Services, configurationFiles);
            files = (PhysicalFileProvider)builder.Environment.ContentRootFileProvider;
            var yaml = builder.Configuration.Sources.OfType<FileConfigurationSource>().ToArray();
            Assert.That(yaml, Has.Length.EqualTo(2));
            Assert.That(yaml.All(source => ReferenceEquals(source.FileProvider, files)), Is.True,
                "YAML must not allocate a separate unowned watcher through SetBasePath.");
            builder.Configuration.SetFileProvider(files); // Exercise ConfigurationManager provider rebuilding.
            Assert.DoesNotThrow(() => files.Watch("appsettings.yaml"));
            await using (var app = builder.Build())
            {
                await app.StartAsync();
                await app.StopAsync();
            }
            Assert.Throws<ObjectDisposedException>(() => files.Watch("appsettings.yaml"),
                "Disposing the host must release the file provider, including fallback content roots.");
        }
        finally
        {
            files?.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }
}
