using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;
using DERP.FunctionalDesign;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command FunctionalDesign()
    {
        var group = new Command("fdd", "Versioned functional-design interviews: answer, preview, review, explicitly apply.");
        AddDecisionDiscovery(group, new[] { "CreateDesign", "SaveDesignAnswers", "ApplyDesign" }.Select(v =>
            new ProcessOperation(v, "FDD interview", "Decisions / database configuration", "Versioned and auditable; no guessed essay settings", DesignGraphs.Get(v))).ToArray(),
            (verb, version) => DesignGraphs.Get(verb, version ?? 1));
        var definitions = new Command("definitions", "Offline questionnaire catalog.");
        BindOffline(definitions, _ => new(DesignCatalog.All.Select(d => new { d.Header, d.Hash }).ToArray())); group.Subcommands.Add(definitions);
        var definitionId = new Argument<string>("definition-id");
        var definitionVersion = new Option<int>("--version") { DefaultValueFactory = _ => 1 };
        var definition = new Command("definition", "Offline source Markdown; --json returns the parsed definition.") { definitionId, definitionVersion };
        BindOffline(definition, p => { var d = DesignCatalog.Get(p.GetValue(definitionId)!, p.GetValue(definitionVersion)); return new(p.GetValue(json) ? d : d.Markdown); });
        group.Subcommands.Add(definition);

        var id = CallerId(); var createCommand = CallerId("--command-id");
        var name = Required("--name", "Interview name; descriptive, not a company/tenant identity.");
        var template = Required("--definition", "Definition ID from fdd definitions.");
        var version = new Option<int>("--definition-version") { DefaultValueFactory = _ => 1 };
        var environment = new Option<string?>("--environment") { Description = "Explicit database configuration scope; omitted means global." };
        var create = new Command("create") { id, createCommand, name, template, version, environment };
        BindFdd(create, true, async (s,p,ct) => new(await s.Create(new(Nonempty(p.GetValue(createCommand)), Nonempty(p.GetValue(id)), p.GetValue(name)!, p.GetValue(template)!, p.GetValue(version), p.GetValue(environment) ?? ""), ct)));
        group.Subcommands.Add(create);
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 }; var offset = new Option<int>("--offset");
        var list = new Command("list") { limit, offset };
        BindFdd(list, false, async (s,p,ct) => new(await s.List(p.GetValue(limit), p.GetValue(offset), ct))); group.Subcommands.Add(list);
        foreach (var verb in new[] { "show", "export", "preview", "answer", "import", "apply" })
        {
            var sessionId = new Argument<Guid>("session-id"); var commandId = CallerId("--command-id");
            var expected = new Option<Guid>("--version") { Required = true, Description = "Current interview version UUID." };
            var question = Required("--question", "Stable question ID."); var value = Required("--value-json", "Typed JSON value: true, false, quoted string, array, or null to clear.");
            var notes = new Option<string?>("--notes"); var reviewed = new Option<bool>("--reviewed");
            var file = Required("--file", "Answered Markdown file; '-' reads stdin."); var fingerprint = Required("--fingerprint", "Fingerprint from the reviewed current plan.");
            var command = new Command(verb) { sessionId };
            if (verb is "answer" or "import" or "apply") command.Options.Add(commandId);
            if (verb is "answer" or "apply") command.Options.Add(expected);
            if (verb == "answer") { command.Options.Add(question); command.Options.Add(value); command.Options.Add(notes); command.Options.Add(reviewed); }
            if (verb == "import") command.Options.Add(file);
            if (verb == "apply") command.Options.Add(fingerprint);
            BindFdd(command, verb is "answer" or "import" or "apply", async (s,p,ct) =>
            {
                var session = Nonempty(p.GetValue(sessionId));
                return verb switch
                {
                    "show" => new(await s.Detail(session, ct)),
                    "export" => new(await s.Export(session, ct)),
                    "preview" => PlanResult(await s.Preview(session, ct)),
                    "answer" => new(await s.SaveAnswers(session, new(Nonempty(p.GetValue(commandId)), Nonempty(p.GetValue(expected)),
                        [new(p.GetValue(question)!, JsonSerializer.Deserialize<JsonElement>(p.GetValue(value)!, DesignDocuments.Json), p.GetValue(reviewed), p.GetValue(notes))]), ct)),
                    "import" => new(await s.Import(session, new(Nonempty(p.GetValue(commandId)), p.GetValue(file) == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(p.GetValue(file)!, ct)), ct)),
                    _ => new(await s.Apply(session, new(Nonempty(p.GetValue(commandId)), Nonempty(p.GetValue(expected)), p.GetValue(fingerprint)!), ct))
                };
            }, raw: verb == "export");
            group.Subcommands.Add(command);
        }
        return group;
    }
    private static CommandResult PlanResult(DesignPlan plan) => new(plan, plan.CanApply ? 0 : 2);
    private void BindFdd(Command command, bool write, Func<FunctionalDesignOperations, ParseResult, CancellationToken, Task<CommandResult>> action, bool raw = false) =>
        BindHost(command, write, async (connection, actor, parse, ct) =>
        {
            await using var source = NpgsqlDataSource.Create(connection);
            return await action(new(source, TimeProvider.System, new CliActor(actor), new TrustedLocalWorkflowAuthorizer()), parse, ct);
        }, raw ? (result, _) => output.Write((string)result.Value) : null);
}
