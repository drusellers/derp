using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions;
using DERP.EdiIntegration;
using DERP.Vendors;
using DERP.Customers;
using DERP.Inventory;
using DERP.OrderToCash;
using Npgsql;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Edi()
    {
        // Keep the existing database-independent utilities untouched.
        var edi = new EdiCommands(input, output, error).Create();
        edi.Description = "X12 file utilities and company-scoped EDI receipt, review and processing.";
        var file = new Argument<string>("file");
        var receive = new Command("receive", "Retain original X12 bytes in the selected company database; never creates an order.") { file };
        BindEdi(receive, true, async (operations, parse, ct) =>
        {
            var path = parse.GetValue(file)!;
            await using var stream = File.OpenRead(path);
            if (stream.Length is < 1 or > EdiDocumentOperations.MaxPayloadBytes)
                throw new ArgumentException("Receive an X12 document up to 256 KB.");
            using var buffer = new MemoryStream();
            var bytes = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(bytes, ct)) > 0)
            {
                if (buffer.Length + read > EdiDocumentOperations.MaxPayloadBytes) throw new ArgumentException("The document exceeds 256 KB.");
                await buffer.WriteAsync(bytes.AsMemory(0, read), ct);
            }
            return new(new { id = await operations.Receive(buffer.ToArray(), "cli", Path.GetFileName(path), ct) });
        });
        edi.Subcommands.Add(receive);
        var inbox = new Command("inbox", "Company inbound receipt inbox.");
        var list = new Command("list", "List the latest 100 inbound receipts.");
        BindEdi(list, false, async (operations, _, ct) => new(await operations.List(ct: ct)));
        inbox.Subcommands.Add(list); edi.Subcommands.Add(inbox);
        var document = new Command("document", "Retained document inspection.");
        var id = new Argument<Guid>("id");
        var show = new Command("show", "Show original receipt and transaction identities.") { id };
        BindEdi(show, false, async (operations, parse, ct) => new(await operations.Get(parse.GetValue(id), ct)
            ?? throw new KeyNotFoundException("EDI document not found.")));
        document.Subcommands.Add(show);
        var inspectId = new Argument<Guid>("id");
        var inspect = new Command("inspect", "Resume inspection after an interrupted receive; does not process an order.") { inspectId };
        BindEdi(inspect, true, async (operations, parse, ct) =>
        {
            await operations.Inspect(parse.GetValue(inspectId), ct);
            return new(new { id = parse.GetValue(inspectId), inspected = true });
        });
        document.Subcommands.Add(inspect); edi.Subcommands.Add(document);
        var transaction = new Command("transaction", "Inspect, review and explicitly process retained ST/SE transactions.");
        var transactionId = new Argument<Guid>("id");
        var transactionShow = new Command("show", "Show transaction identity, results and retained processing history.") { transactionId };
        BindEdi(transactionShow, false, async (operations, parse, ct) => new(await operations.GetTransaction(parse.GetValue(transactionId), ct)
            ?? throw new KeyNotFoundException("EDI transaction not found.")));
        transaction.Subcommands.Add(transactionShow);
        var previewId = new Argument<Guid>("id");
        var preview = new Command("preview", "Resolve and retain an expiring review; creates no order. Requires an audit actor.") { previewId };
        BindEdiServices(preview, true, async (services, parse, ct) => new(await services.GetRequiredService<EdiProcessingOperations>().Preview(parse.GetValue(previewId), ct)));
        transaction.Subcommands.Add(preview);
        foreach (var verb in new[] { "process", "retry" })
        {
            var processId = new Argument<Guid>("id");
            var review = new Option<string>("--review") { Required = true, Description = "Fingerprint from a fresh preview by this actor." };
            var confirm = new Option<bool>("--confirm") { Description = "Explicitly confirm the reviewed business data." };
            var command = new Command(verb, "Explicitly create a draft or associate the unchanged existing business order; never auto-approves.") { processId, review, confirm };
            BindEdiServices(command, true, async (services, parse, ct) =>
            {
                var operations = services.GetRequiredService<EdiProcessingOperations>();
                var approval = new EdiProcessingApproval(parse.GetValue(review)!, parse.GetValue(confirm));
                var sales = services.GetRequiredService<SalesAccounting>();
                return new(verb == "retry"
                    ? await operations.Retry(sales, parse.GetValue(processId), approval, ct)
                    : await operations.Process(sales, parse.GetValue(processId), approval, ct));
            });
            transaction.Subcommands.Add(command);
        }
        var resolveId = new Argument<Guid>("id");
        var selectedPartner = new Option<Guid>("--partner") { Required = true };
        var confirmPartner = new Option<bool>("--confirm");
        var resolve = new Command("resolve-partner", "Explicitly select an unresolved transaction's enrolled customer partner; validates agreement and requires a fresh review.") { resolveId, selectedPartner, confirmPartner };
        BindEdiServices(resolve, true, async (services, parse, ct) =>
        {
            await services.GetRequiredService<EdiProcessingOperations>().ResolvePartner(parse.GetValue(resolveId), parse.GetValue(selectedPartner), parse.GetValue(confirmPartner), ct);
            return new(new { id = parse.GetValue(resolveId), partnerId = parse.GetValue(selectedPartner), resolved = true });
        });
        transaction.Subcommands.Add(resolve);
        edi.Subcommands.Add(transaction);
        foreach (var (name, item) in new[] { ("item-reference", true), ("location-reference", false) })
        {
            var group = new Command(name, "Exact versioned partner mappings; deactivate instead of deleting.");
            var partnerId = new Argument<Guid>("partner-id");
            var mappingList = new Command("list", "List retained mappings for an enrolled partner.") { partnerId };
            BindEdiServices(mappingList, false, async (services, parse, ct) =>
            {
                var references = services.GetRequiredService<PartnerReferenceOperations>();
                if (item) return new(await references.Items(parse.GetValue(partnerId), ct));
                return new(await references.Locations(parse.GetValue(partnerId), ct));
            });
            group.Subcommands.Add(mappingList);
            var mappingFile = new Argument<string>("file") { Description = "SavePartnerItemReference / SavePartnerLocationReference JSON, or - for stdin; includes stable id and expectedVersion." };
            var save = new Command("save", "Create, change or deactivate one mapping using the shared version/ownership checks; never creates master data.") { mappingFile };
            BindEdiServices(save, true, async (services, parse, ct) =>
            {
                var references = services.GetRequiredService<PartnerReferenceOperations>();
                if (item) return new(await references.SaveItem(await EdiRequest<SavePartnerItemReference>(parse.GetValue(mappingFile)!, ct), ct));
                return new(await references.SaveLocation(await EdiRequest<SavePartnerLocationReference>(parse.GetValue(mappingFile)!, ct), ct));
            });
            group.Subcommands.Add(save); edi.Subcommands.Add(group);
        }
        var metrics = new Command("metrics", "Read actual company-wide EDI counts and transaction volume; no processing.");
        BindEdiServices(metrics, false, async (services, _, ct) => new(await services.GetRequiredService<EdiWorkspaceOperations>().Metrics(ct)));
        edi.Subcommands.Add(metrics);
        var attention = new Command("attention", "Retained processing exceptions.");
        var attentionList = new Command("list", "List up to 100 transactions needing attention with latest retained diagnostics.");
        BindEdiServices(attentionList, false, async (services, _, ct) => new(await services.GetRequiredService<EdiWorkspaceOperations>().Attention(ct)));
        attention.Subcommands.Add(attentionList); edi.Subcommands.Add(attention);
        return edi;
    }

    private async Task<T> EdiRequest<T>(string path, CancellationToken ct)
    {
        using var file = path == "-" ? null : new StreamReader(path, new UTF8Encoding(false, true));
        var reader = (TextReader?)file ?? input;
        var builder = new StringBuilder(); var buffer = new char[4096]; int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            if (builder.Length + read > 65536) throw new ArgumentException("Mapping JSON must fit 64 KB.");
            builder.Append(buffer, 0, read);
        }
        return JsonSerializer.Deserialize<T>(builder.ToString(), new JsonSerializerOptions(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true })
            ?? throw new JsonException("Supply a mapping request object.");
    }

    private void BindEdi(Command command, bool writes,
        Func<EdiDocumentOperations, ParseResult, CancellationToken, Task<CommandResult>> action) =>
        BindEdiServices(command, writes, (services, parse, ct) => action(services.GetRequiredService<EdiDocumentOperations>(), parse, ct));

    private void BindEdiServices(Command command, bool writes,
        Func<IServiceProvider, ParseResult, CancellationToken, Task<CommandResult>> action) =>
        BindHost(command, writes, async (connectionString, actorId, parse, ct) =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICurrentActor>(new CliActor(actorId));
            services.AddSingleton<IOperationAuthorizer>(new TrustedLocalWorkflowAuthorizer());
            services.AddSingleton<DERP.Abstractions.Events.IEventPublisherFactory>(DERP.ApplicationComposition.EventPublisherComposition.Create(new CliActor(actorId)));
            services.AddDerpVendors(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; });
            services.AddDerpEdiIntegration(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; });
            services.AddDerpCustomers(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; });
            services.AddDerpInventory(o => { o.ConnectionString = connectionString; o.EnableRetryOnFailure = false; });
            services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            services.AddScoped(sp => new SalesAccounting(sp.GetRequiredService<NpgsqlDataSource>(),
                new(Guid.Empty, Guid.Empty, Guid.Empty), TimeProvider.System, sp.GetRequiredService<ICurrentActor>(),
                sp.GetRequiredService<IOperationAuthorizer>(), eventPublishers: sp.GetRequiredService<DERP.Abstractions.Events.IEventPublisherFactory>()));
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            return await action(scope.ServiceProvider, parse, ct);
        });
}
