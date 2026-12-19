using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.OrderToCash;
using DERP.WarehouseManagement;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private sealed record WarehouseWorkInput(Guid OrderId, Guid WarehouseId, WorkAllocation[]? Allocations,
        bool Picking, bool Packing, Guid? StagingBinId, string? Worker, Guid LineId, Guid GrantId,
        PickConfirmationKind Kind, decimal Quantity, DateOnly Date, string? Reason,
        Guid CartonId, string? Label, bool Closed, string? FreightProvider);

    private Command WarehouseWork()
    {
        var group = new Command("warehouse-work", "Warehouse execution: durable picking, protected staging, cartons and dispatch. Audit labels are not authentication.");
        foreach (var verb in new[] { "get", "queue", "outbound-queue", "create", "release", "claim", "assign", "start", "confirm-pick", "add-carton", "pack", "close-carton", "ready", "reopen", "cancel", "dispatch", "set-policy" })
        {
            var read = verb is "get" or "queue" or "outbound-queue";
            var resource = new Argument<Guid>(verb is "queue" or "outbound-queue" or "set-policy" ? "warehouse-id" : "shipment-id");
            var commandId = CallerId();
            var version = new Option<Guid>("--version") { Required = !read && verb != "create", Description = "Expected current shipment version, or warehouse version for set-policy." };
            var file = Required("--file", "JSON request object (use '-' for stdin); see docs/warehouse-execution.md.");
            var needsFile = verb is "create" or "assign" or "confirm-pick" or "add-carton" or "pack" or "close-carton" or "cancel" or "dispatch" or "set-policy";
            var command = new Command(verb, "Uses the same authorized, atomic, retry-safe warehouse boundary as Web and HTTP.") { resource };
            if (!read) command.Options.Add(commandId);
            if (!read && verb != "create") command.Options.Add(version);
            if (needsFile) command.Options.Add(file);
            BindHost(command, !read, async (connectionString, actorId, parse, ct) =>
            {
                await using var source = NpgsqlDataSource.Create(connectionString);
                var actor = new CliActor(actorId); var access = new TrustedLocalWorkflowAuthorizer();
                var publishers = DERP.ApplicationComposition.EventPublisherComposition.Create(actor);
                var sales = new SalesAccounting(source, new AccountingAccounts(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, actor, access, eventPublishers: publishers);
                var work = new WarehouseExecutionOperations(source, actor, TimeProvider.System, access, sales, publishers);
                var id = Nonempty(parse.GetValue(resource));
                if (verb == "get") return new(await work.Inspect(id, ct));
                if (verb == "queue") return new(await work.WorkQueue(id, ct: ct));
                if (verb == "outbound-queue") return new(await work.OutboundQueue(id, ct: ct));
                WarehouseWorkInput? r = null;
                if (needsFile)
                {
                    var path = parse.GetValue(file)!;
                    var json = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
                    r = JsonSerializer.Deserialize<WarehouseWorkInput>(json, new JsonSerializerOptions(CliOutput.JsonOptions)
                        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow }) ?? throw new ArgumentException("Supply a JSON request object.");
                }
                var cid = Nonempty(parse.GetValue(commandId)); var expected = parse.GetValue(version);
                object result = verb switch
                {
                    "create" => await work.Create(cid, id, r!.OrderId, r.WarehouseId, r.Allocations ?? [], r.Picking, r.Packing, r.StagingBinId, ct),
                    "release" => await work.Release(cid, id, expected, ct),
                    "claim" => await work.Claim(cid, id, expected, ct),
                    "assign" => await work.Assign(cid, id, expected, r!.Worker ?? "", ct),
                    "start" => await work.Start(cid, id, expected, ct),
                    "confirm-pick" => await work.ConfirmPick(cid, id, expected, r!.LineId, r.GrantId, r.Kind, r.Quantity, r.Date, r.Reason ?? "", ct),
                    "add-carton" => await work.AddCarton(cid, id, expected, r!.CartonId, r.Label ?? "", ct),
                    "pack" => await work.Pack(cid, id, expected, r!.CartonId, r.LineId, r.Quantity, ct),
                    "close-carton" => await work.CloseCarton(cid, id, expected, r!.CartonId, r.Closed, ct),
                    "ready" => await work.Ready(cid, id, expected, ct),
                    "reopen" => await work.Reopen(cid, id, expected, ct),
                    "cancel" => await work.Cancel(cid, id, expected, r!.Reason ?? "", ct),
                    "dispatch" => await work.Dispatch(cid, id, expected, r!.Date, r.FreightProvider, ct),
                    "set-policy" => await work.SetPolicy(cid, id, expected, r!.Picking, r.Packing, ct),
                    _ => throw new ArgumentException("Unknown warehouse operation.")
                };
                return new(result);
            });
            if (verb == "confirm-pick")
                DescribeOperation(command, "DERP.WarehouseManagement", DERP.ModuleDeclarations.WarehouseManagementPublicSurface.ConfirmPickOperationId);
            group.Subcommands.Add(command);
        }
        return group;
    }
}
