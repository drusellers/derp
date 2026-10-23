using System.CommandLine;
using DERP.Llm;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Llm()
    {
        var group = new Command("llm", "LLM catalog administration. Approvals and profiles are managed in the application.");
        var catalog = new Command("catalog", "Shared durable models.dev metadata; no credentials or inference requests.");
        foreach (var verb in new[] { "refresh", "status" })
        {
            var command = new Command(verb, verb == "refresh" ? "Explicitly refresh the durable catalog; requires an audit actor." : "Read catalog freshness and counts.");
            BindHost(command, verb == "refresh", async (connection, actor, _, ct) =>
            {
                await using var source = NpgsqlDataSource.Create(connection);
                // Fixed public download; connection secrets are never attached to this client.
                using var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };
                var store = new LlmStore(source, TimeProvider.System, new CliActor(actor), new TrustedLocalWorkflowAuthorizer());
                var operations = new LlmCatalogOperations(store, new LlmModelCatalog(client, TimeProvider.System));
                if (verb == "status") return new(await operations.Status(ct));
                var result = await operations.Refresh(ct);
                return new(result, result.Success ? 0 : 5);
            });
            catalog.Subcommands.Add(command);
        }
        group.Subcommands.Add(catalog);
        return group;
    }
}
