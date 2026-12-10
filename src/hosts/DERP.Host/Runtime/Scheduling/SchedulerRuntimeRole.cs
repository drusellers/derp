using DERP.Scheduling;
using Quartz;

namespace DERP.Host.Runtime.Scheduling;

public sealed class SchedulerRuntimeRole : IRuntimeRole
{
    public string Key => "scheduler";
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var options = JobWorkerOptions.Read(configuration);
        if (!options.AllowedOperations.Contains("scheduling.workers.run", StringComparer.Ordinal))
        {
            services.AddHostedService<IdleSchedulerRuntime>();
            return;
        }
        var misfireSeconds = configuration.GetValue("Scheduling:Worker:MisfireThresholdSeconds", 60);
        if (misfireSeconds is < 1 or > 3600) throw new ArgumentException("Misfire threshold must be 1–3600 seconds.");
        services.AddQuartz(q =>
        {
            q.MisfireThreshold = TimeSpan.FromSeconds(misfireSeconds);
            q.SchedulerName = "DERP";
            q.SchedulerId = "AUTO";
            q.UseDefaultThreadPool(pool => pool.MaxConcurrency = 4);
            q.UsePersistentStore(store =>
            {
                store.UseProperties = true;
                store.PerformSchemaValidation = true;
                store.UsePostgres(postgres =>
                {
                    postgres.ConnectionString = configuration.GetConnectionString("Derp")
                        ?? throw new InvalidOperationException("ConnectionStrings:Derp is required.");
                    postgres.TablePrefix = "quartz.qrtz_";
                });
                store.UseSystemTextJsonSerializer();
                store.UseClustering(cluster =>
                {
                    cluster.CheckinInterval = TimeSpan.FromSeconds(10);
                    cluster.CheckinMisfireThreshold = TimeSpan.FromSeconds(30);
                });
            });
        });
        services.AddQuartzHostedService(o => { o.WaitForJobsToComplete = true; o.AwaitApplicationStarted = false; });
        services.AddHostedService<ScheduleReconciler>();
    }

    private sealed class IdleSchedulerRuntime : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            Serilog.Log.Warning("Scheduler role is idle: the explicit scheduling.workers.run service grant is missing.");
            return Task.CompletedTask;
        }
    }
}
