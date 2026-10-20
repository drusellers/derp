using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.EDI;

namespace DERP.CLI;

/// <summary>Local file conversion only. No database, business processing or network delivery.</summary>
internal sealed class EdiCommands(TextReader input, TextWriter output, TextWriter error)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public Command Create()
    {
        var edi = new Command("edi", "Read, write and structurally validate X12 interchange files.");
        edi.Subcommands.Add(DocumentCommand("read", "Convert X12 to editable JSON on stdout (or --output)."));
        edi.Subcommands.Add(DocumentCommand("write", "Convert interchange JSON to X12 on stdout (or --output)."));
        edi.Subcommands.Add(DocumentCommand("validate", "Validate X12 envelopes, counts and control numbers; not transaction schemas."));
        var file = new Argument<string>("file") { Description = "Trading-partner JSON file, or - for stdin." };
        var partner = new Command("partner-validate", "Validate a trading-partner JSON profile.") { file };
        Bind(partner, async (parse, ct) =>
        {
            var profile = Deserialize<TradingPartner>(await ReadAsync(parse.GetValue(file)!, ct));
            profile.Validate();
            await output.WriteLineAsync($"Partner '{profile.Code}' configuration is valid.");
        });
        edi.Subcommands.Add(partner);
        return edi;
    }

    private Command DocumentCommand(string name, string description)
    {
        var file = new Argument<string>("file") { Description = "Input file, or - for stdin." };
        var destination = new Option<string?>("--output") { Description = "Create a new output file; default is stdout. Existing files are never overwritten." };
        var partner = new Option<string?>("--partner") { Description = "Optional trading-partner JSON profile to check." };
        var direction = new Option<string>("--direction")
        {
            Description = "Partner validation direction: inbound or outbound. Defaults to inbound for read/validate, outbound for write.",
            DefaultValueFactory = _ => name == "write" ? "outbound" : "inbound"
        };
        direction.AcceptOnlyFromAmong("inbound", "outbound");
        var command = new Command(name, description) { file, partner, direction };
        if (name != "validate") command.Options.Add(destination);
        Bind(command, async (parse, ct) =>
        {
            var content = await ReadAsync(parse.GetValue(file)!, ct);
            var document = name == "write" ? Deserialize<X12Document>(content) : X12Codec.Read(content);
            // Write validates in-memory documents before partner checks or file creation.
            var x12 = X12Codec.Write(document);
            if (parse.GetValue(partner) is { } partnerPath)
            {
                var profile = Deserialize<TradingPartner>(await File.ReadAllTextAsync(partnerPath, ct));
                profile.Validate(document, parse.GetValue(direction) == "inbound" ? EdiDirection.Inbound : EdiDirection.Outbound);
            }
            if (name == "validate")
            {
                await output.WriteLineAsync("X12 envelope is valid (transaction implementation-guide validation is not performed).");
                return;
            }
            var result = name == "write" ? x12 : JsonSerializer.Serialize(document, Json);
            if (parse.GetValue(destination) is { } path && path != "-")
            {
                await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                await writer.WriteAsync(result.AsMemory(), ct);
            }
            else
                await output.WriteAsync(result.AsMemory(), ct);
        });
        return command;
    }

    private void Bind(Command command, Func<ParseResult, CancellationToken, Task> action)
    {
        command.SetAction(async (parse, ct) =>
        {
            try
            {
                await action(parse, ct);
                return 0;
            }
            catch (OperationCanceledException) { await error.WriteLineAsync("Error: Command cancelled."); return 130; }
            catch (Exception exception) when (exception is FormatException or JsonException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                await error.WriteLineAsync($"Error: {exception.Message}");
                return 2;
            }
        });
    }

    private async Task<string> ReadAsync(string path, CancellationToken ct) =>
        path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);

    private static T Deserialize<T>(string text) =>
        JsonSerializer.Deserialize<T>(text, Json) ?? throw new JsonException("Expected a JSON object.");
}
