using DERP.Host.Runtime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
namespace DERP.Web.Tests;
public sealed class RuntimeExecutionConfigurationTests
{
    [Test]
    public void API_and_UI_can_administer_intent_without_validating_unused_worker_settings()
    {
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["ConnectionStrings:Derp"]="Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1",
            ["Scheduling:Worker:ActorId"]="",["Events:Worker:ActorId"]=""
        }).Build();
        var services=new ServiceCollection();
        SharedApplicationServices.Add(services,configuration,new Environment(),RuntimeOptions.Read(configuration,"Development","ui,api"));
        Assert.That(services.Single(s=>s.ServiceType==typeof(DERP.Scheduling.JobWorkerOptions)).ImplementationInstance,
            Is.TypeOf<DERP.Scheduling.JobWorkerOptions>());
        Assert.Throws<ArgumentException>(()=>SharedApplicationServices.Add(new ServiceCollection(),configuration,new Environment(),
            RuntimeOptions.Read(configuration,"Development","scheduler")));
        Assert.Throws<ArgumentException>(()=>SharedApplicationServices.Add(new ServiceCollection(),configuration,new Environment(),
            RuntimeOptions.Read(configuration,"Development","events")));
    }
    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; }="Development";
        public string ApplicationName { get; set; }="derp-host";
        public string ContentRootPath { get; set; }=AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; }=new NullFileProvider();
    }
}
