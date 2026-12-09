using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.ApplicationComposition;
using DERP.EventManagement;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private sealed class EventFilters
    {
        public Option<DateTimeOffset?> From { get; } = new("--from");
        public Option<DateTimeOffset?> To { get; } = new("--to");
        public Option<string?> Type { get; } = new("--type");
        public Option<Guid?> Correlation { get; } = new("--correlation-id");
        public Option<string?> EntityType { get; } = new("--entity-type");
        public Option<Guid?> EntityId { get; } = new("--entity-id");
        public Option<int> Limit { get; } = new("--limit") { DefaultValueFactory = _ => 50 };
        public Option<int> Offset { get; } = new("--offset");
        public void Add(Command command) { foreach (var option in new Option[] { From, To, Type, Correlation, EntityType, EntityId, Limit, Offset }) command.Options.Add(option); }
        public EventQuery Read(ParseResult p) => new(p.GetValue(From), p.GetValue(To), p.GetValue(Type), p.GetValue(Correlation), p.GetValue(EntityType), p.GetValue(EntityId), p.GetValue(Limit), p.GetValue(Offset));
    }
    private void AddEventOperations(Command events)
    {
        var catalog = new Command("catalog", "Code-only event contracts; no database required.");
        var module = new Option<string?>("--module"); var search = new Option<string?>("--search"); var catalogLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var catalogOffset = new Option<int>("--offset");
        var classification = new Option<EventClassification?>("--classification"); var contractStatus = new Option<EventContractStatus?>("--status");
        var catalogList = new Command("list", "List bounded event types.") { module, search, catalogLimit, catalogOffset, classification, contractStatus };
        BindEvent(catalogList, false, async (s, p, ct) => await s.GetRequiredService<EventCatalog>().ListEventTypes(new(Module: p.GetValue(module), Classification: p.GetValue(classification), Status: p.GetValue(contractStatus), Search: p.GetValue(search), Limit: p.GetValue(catalogLimit), Offset: p.GetValue(catalogOffset)), ct), true);
        var type = new Argument<string>("type"); var catalogShow = new Command("show", "Inspect a registered type/schema.") { type };
        BindEvent(catalogShow, false, async (s, p, ct) => await s.GetRequiredService<EventCatalog>().GetEventType(p.GetValue(type)!, ct), true);
        catalog.Subcommands.Add(catalogList); catalog.Subcommands.Add(catalogShow); events.Subcommands.Add(catalog);
        var modules = new Command("modules", "Module event surfaces, including intentionally empty ones.");
        var modulesList = new Command("list"); BindEvent(modulesList, false, async (s, _, ct) => await s.GetRequiredService<EventCatalog>().ListEventModules(ct), true);
        var key = new Argument<string>("key"); var modulesShow = new Command("show") { key }; BindEvent(modulesShow, false, async (s, p, ct) => await s.GetRequiredService<EventCatalog>().GetModuleEvents(p.GetValue(key)!, ct), true);
        modules.Subcommands.Add(modulesList); modules.Subcommands.Add(modulesShow); events.Subcommands.Add(modules);
        var topology = new Command("topology", "Configured relationships, not runtime propagation."); BindEvent(topology, false, async (s, _, ct) => await s.GetRequiredService<EventCatalog>().GetEventTopology(ct), true); events.Subcommands.Add(topology);
        var list = new Command("list", "List event metadata within a maximum 31-day window."); var filters = new EventFilters(); filters.Add(list);
        BindEvent(list, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().ListEvents(filters.Read(p), ct)); events.Subcommands.Add(list);
        var eventId = new Argument<Guid>("id"); var payload = new Option<bool>("--payload"); var show = new Command("show", "Inspect an event; payload requires independent permission.") { eventId, payload };
        BindEvent(show, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().GetEvent(p.GetValue(eventId), p.GetValue(payload), ct)); events.Subcommands.Add(show);
        var traceId = new Argument<Guid>("id"); var depth = new Option<int>("--max-depth") { DefaultValueFactory = _ => 8 }; var nodes = new Option<int>("--max-nodes") { DefaultValueFactory = _ => 100 };
        var trace = new Command("trace", "Bounded causal traversal; not a correlation search.") { traceId, depth, nodes };
        BindEvent(trace, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().GetTrace(p.GetValue(traceId), p.GetValue(depth), p.GetValue(nodes), ct)); events.Subcommands.Add(trace);
        var subscriptions = new Command("subscriptions", "Inspect/pause/resume code-owned subscriber identities.");
        var subLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var subOffset = new Option<int>("--offset"); var subSearch = new Option<string?>("--search");
        var subsList = new Command("list") { subLimit, subOffset, subSearch };
        BindEvent(subsList, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().ListSubscriptions(p.GetValue(subSearch), p.GetValue(subLimit), p.GetValue(subOffset), ct));
        var subKey = new Argument<string>("id-or-key"); var subsShow = new Command("show") { subKey };
        BindEvent(subsShow, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().GetSubscription(p.GetValue(subKey)!, ct));
        subscriptions.Subcommands.Add(subsList); subscriptions.Subcommands.Add(subsShow);
        subscriptions.Subcommands.Add(Control("enable", true)); subscriptions.Subcommands.Add(Control("disable", true)); events.Subcommands.Add(subscriptions);
        var deliveries = new Command("deliveries", "Delivery state, retained attempts and dead-letter redrive.");
        var deliveryFilters = new EventFilters(); var deliveryList = new Command("list"); deliveryFilters.Add(deliveryList);
        var status = new Option<string?>("--status"); var subscriptionId = new Option<Guid?>("--subscription-id"); deliveryList.Options.Add(status); deliveryList.Options.Add(subscriptionId);
        BindEvent(deliveryList, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().ListDeliveries(new(deliveryFilters.Read(p), p.GetValue(subscriptionId), p.GetValue(status), p.GetValue(deliveryFilters.Limit), p.GetValue(deliveryFilters.Offset)), ct));
        var deliveryId = new Argument<Guid>("id"); var deliveryShow = new Command("show") { deliveryId };
        BindEvent(deliveryShow, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().GetDelivery(p.GetValue(deliveryId), ct));
        var attemptId = new Argument<Guid>("id"); var attemptLimit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var attemptOffset = new Option<int>("--offset"); var attempts = new Command("attempts") { attemptId, attemptLimit, attemptOffset };
        BindEvent(attempts, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().ListAttempts(p.GetValue(attemptId), p.GetValue(attemptLimit), p.GetValue(attemptOffset), ct));
        deliveries.Subcommands.Add(deliveryList); deliveries.Subcommands.Add(deliveryShow); deliveries.Subcommands.Add(attempts); deliveries.Subcommands.Add(Control("redrive", false)); events.Subcommands.Add(deliveries);
        var metrics = new Command("metrics", "Bounded scoped counts/throughput; not a broker depth estimate."); var metricFilters = new EventFilters(); metricFilters.Add(metrics);
        var hours = new Option<int>("--bucket-hours") { DefaultValueFactory = _ => 1 }; metrics.Options.Add(hours);
        BindEvent(metrics, false, async (s, p, ct) => await s.GetRequiredService<EventQueries>().GetMetrics(metricFilters.Read(p), p.GetValue(hours), ct)); events.Subcommands.Add(metrics);

        Command Control(string name, bool subscription)
        {
            var target = new Argument<string>("id-or-key"); var commandId = new Option<Guid>("--command-id") { Required = true }; var revision = new Option<Guid>("--expected-revision") { Required = true }; var reason = Required("--reason", "Audit reason (1–1000 characters).");
            var command = new Command(name, "Audited idempotent control; never edits events or resets attempt history.") { target, commandId, revision, reason };
            BindEvent(command, true, async (s, p, ct) =>
            {
                var id = subscription ? (await s.GetRequiredService<EventQueries>().GetSubscription(p.GetValue(target)!, ct)).Id : Guid.Parse(p.GetValue(target)!);
                var request = new EventControlCommand(p.GetValue(commandId), id, p.GetValue(revision), p.GetValue(reason)!); var operations = s.GetRequiredService<EventOperations>();
                return name == "enable" ? await operations.Enable(request, ct) : name == "disable" ? await operations.Disable(request, ct) : await operations.Redrive(request, ct);
            }); return command;
        }
    }
    private void BindEvent(Command command, bool writes, Func<IServiceProvider, ParseResult, CancellationToken, Task<object>> action, bool codeOnly = false)
    {
        async Task<object> Run(string? connectionString, string actorId, ParseResult parse, CancellationToken ct)
        {
            var services = new ServiceCollection(); services.AddSingleton<ICurrentActor>(new CliActor(actorId)); services.AddSingleton<IOperationAuthorizer>(new TrustedLocalWorkflowAuthorizer());
            services.AddScoped<IEventResourceVisibility, TrustedLocalEventResourceVisibility>();
            if (connectionString is null) services.AddDerpApplicationServices();
            else { services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString)); services.AddDerpBusinessData(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; }); }
            await using var provider = services.BuildServiceProvider(validateScopes: true); await using var scope = provider.CreateAsyncScope(); return await action(scope.ServiceProvider, parse, ct);
        }
        if (!codeOnly) { BindHost(command, writes, async (connectionString, actorId, parse, ct) => new(await Run(connectionString, actorId, parse, ct))); return; }
        commandEffects.AddOrUpdate(command, new(false));
        command.SetAction(async (parse, ct) =>
        {
            try { new CliOutput(output).Write(await Run(null, "cli-read-only", parse, ct), JsonOutput(parse)); return 0; }
            catch (KeyNotFoundException e) { return Failure(parse, 3, e.Message); }
            catch (ArgumentException e) { return Failure(parse, 2, e.Message); }
            catch (OperationCanceledException) { return Failure(parse, 130, "Command cancelled."); }
        });
    }
}
