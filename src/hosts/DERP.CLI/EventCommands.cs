using System.CommandLine;
using DERP.Abstractions;
using DERP.ApplicationComposition;
using DERP.EventManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.CommandLine.Parsing;
using DERP.Abstractions.Events;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private readonly Option<string?> eventsFormat = new("--format") { Recursive = true, Description = "Events-local output format: json (also --json)." };
    private bool JsonOutput(ParseResult parse) => parse.GetValue(json) || parse.GetResult(eventsFormat)?.GetValueOrDefault<string?>() == "json";

    private Command Events()
    {
        var events = new Command("events", "Event catalog, retained delivery operations and finite consumer drain.");
        eventsFormat.AcceptOnlyFromAmong("json"); events.Options.Add(eventsFormat);
        AddEventOperations(events);
        var maximum = new Option<int>("--max-deliveries") { DefaultValueFactory = _ => 100 };
        var seconds = new Option<int>("--max-seconds") { DefaultValueFactory = _ => 60 };
        var drain = new Command("drain", "Process immediately eligible deliveries within finite bounds; never wait for future retries. Requires configured consumer principal grants.") { maximum, seconds };
        BindHost(drain, true, async (connectionString, actorId, parse, ct) =>
        {
            var configuration = new ConfigurationBuilder().AddEventRuntimeOverrides(connectionString,
                Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), []).Build();
            using var configurationLifetime = configuration as IDisposable;
            var options = EventHostConfiguration.WorkerOptions(configuration);
            var services = new ServiceCollection();
            services.AddSingleton(options); services.AddSingleton<EventWorkerPrincipal>();
            services.AddSingleton<ICurrentActor>(sp => sp.GetRequiredService<EventWorkerPrincipal>());
            services.AddSingleton<IOperationAuthorizer>(sp => sp.GetRequiredService<EventWorkerPrincipal>());
            services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            services.AddDerpBusinessData(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; });
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            return new(await scope.ServiceProvider.GetRequiredService<EventDispatcher>().Drain(new(parse.GetValue(maximum), parse.GetValue(seconds)), ct));
        });
        events.Subcommands.Add(drain);
        return events;
    }
}
