using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.Abstractions.Scheduling;
using DERP.ApplicationComposition;
using DERP.RuntimeManagement;
using DERP.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Runtime()
    {
        var runtime = new Command("runtime", "Inspect process lifetimes and runtime roles; no remote lifecycle controls.");
        var instances = new Command("instances");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var offset = new Option<int>("--offset");
        var list = new Command("list") { limit, offset };
        BindPlatform(list, false, async (s,p,ct) => await s.GetRequiredService<RuntimeQueries>().List(p.GetValue(limit),p.GetValue(offset),ct));
        var id = new Argument<string>("id"); var describe = new Command("describe") { id };
        BindPlatform(describe,false,async(s,p,ct) => await s.GetRequiredService<RuntimeQueries>().Describe(p.GetValue(id)!,ct));
        instances.Subcommands.Add(list); instances.Subcommands.Add(describe); runtime.Subcommands.Add(instances);
        var roles = new Command("roles"); var roleList = new Command("list");
        BindEvent(roleList, false, (_,_,_) => Task.FromResult<object>(RuntimeRoles.All), codeOnly: true);
        roles.Subcommands.Add(roleList); runtime.Subcommands.Add(roles); return runtime;
    }
    private Command Jobs()
    {
        var jobs = new Command("jobs", "Code-defined jobs, durable schedules and execution evidence. Commands never execute jobs inline.");
        var definitions = new Command("definitions");
        var listDefinitions = new Command("list");
        var definitionsLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var definitionsOffset = new Option<int>("--offset");
        listDefinitions.Options.Add(definitionsLimit); listDefinitions.Options.Add(definitionsOffset);
        BindEvent(listDefinitions,false,async(s,p,ct) => await s.GetRequiredService<JobCatalog>().List(p.GetValue(definitionsLimit),p.GetValue(definitionsOffset),ct),codeOnly:true);
        var key = new Argument<string>("key"); var definition = new Command("describe") { key };
        BindEvent(definition,false,async(s,p,ct) => await s.GetRequiredService<JobCatalog>().Describe(p.GetValue(key)!,ct),codeOnly:true);
        definitions.Subcommands.Add(listDefinitions); definitions.Subcommands.Add(definition); jobs.Subcommands.Add(definitions);
        var schedules = new Command("schedules");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var offset = new Option<int>("--offset"); var filter = new Option<string?>("--job-key");
        var list = new Command("list") { limit, offset, filter };
        BindPlatform(list,false,async(s,p,ct) => await s.GetRequiredService<JobOperations>().ListSchedules(p.GetValue(limit),p.GetValue(offset),p.GetValue(filter),ct));
        schedules.Subcommands.Add(list);
        var scheduleId = new Argument<Guid>("id"); var show = new Command("describe") { scheduleId };
        BindPlatform(show,false,async(s,p,ct) => await s.GetRequiredService<JobOperations>().GetSchedule(p.GetValue(scheduleId),ct)); schedules.Subcommands.Add(show);
        foreach (var action in new[] { "create", "update" })
        {
            var file = Required("--file", "SaveJobSchedule JSON; '-' reads stdin. Creation requires a caller-selected ID; updates require ExpectedRevision.");
            var command = new Command(action) { file };
            BindPlatform(command,true,async(s,p,ct) =>
            {
                var text = p.GetValue(file) == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(p.GetValue(file)!,ct);
                var request = JsonSerializer.Deserialize<SaveJobSchedule>(text,JobParameters.Json) ?? throw new ArgumentException("Schedule JSON is required.");
                if ((request.ExpectedRevision is null) != (action == "create")) throw new ArgumentException("Creation omits ExpectedRevision; update requires it.");
                return await s.GetRequiredService<JobOperations>().Save(request,ct);
            }); schedules.Subcommands.Add(command);
        }
        foreach (var action in new[] { "pause", "resume", "run" })
        {
            var id = new Argument<Guid>("id"); var identity = new Option<Guid>(action == "run" ? "--request-id" : "--expected-revision") { Required = true };
            var command = new Command(action) { id, identity };
            BindPlatform(command,true,async(s,p,ct) =>
            {
                var ops = s.GetRequiredService<JobOperations>();
                if (action == "run") return await ops.Run(new(p.GetValue(id),p.GetValue(identity)),ct);
                var request = new ControlJobSchedule(p.GetValue(id),p.GetValue(identity));
                return action == "pause" ? await ops.Pause(request,ct) : await ops.Resume(request,ct);
            }); schedules.Subcommands.Add(command);
        }
        jobs.Subcommands.Add(schedules);
        var executions = new Command("executions");
        var executionLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var executionOffset = new Option<int>("--offset"); var scheduleFilter = new Option<Guid?>("--schedule-id");
        var history = new Command("list") { executionLimit, executionOffset, scheduleFilter };
        BindPlatform(history,false,async(s,p,ct) => await s.GetRequiredService<JobOperations>().ListExecutions(p.GetValue(executionLimit),p.GetValue(executionOffset),p.GetValue(scheduleFilter),ct));
        var executionId = new Argument<Guid>("id"); var inspect = new Command("describe") { executionId };
        BindPlatform(inspect,false,async(s,p,ct) => await s.GetRequiredService<JobOperations>().GetExecution(p.GetValue(executionId),ct));
        executions.Subcommands.Add(history); executions.Subcommands.Add(inspect); jobs.Subcommands.Add(executions); return jobs;
    }
    private void BindPlatform(Command command, bool writes, Func<IServiceProvider,ParseResult,CancellationToken,Task<object>> action) =>
        BindHost(command,writes,async(connectionString,actorId,parse,ct) =>
        {
            var configuration = new ConfigurationBuilder().AddEventRuntimeOverrides(connectionString,Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"),[]).Build();
            using var configurationLifetime = configuration as IDisposable;
            var services = new ServiceCollection(); services.AddSingleton<IConfiguration>(configuration);
            services.AddSingleton<ICurrentActor>(new CliActor(actorId)); services.AddSingleton<IOperationAuthorizer>(new TrustedLocalWorkflowAuthorizer());
            services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            services.AddDerpBusinessData(o => { o.ConnectionString=connectionString; o.EnableRetryOnFailure=false; });
            await using var provider = services.BuildServiceProvider(validateScopes:true); await using var scope = provider.CreateAsyncScope();
            return new(await action(scope.ServiceProvider,parse,ct));
        });
}
