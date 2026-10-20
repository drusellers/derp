using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Spectre.Console;

namespace DERP.CLI;

public sealed class CliOutput(TextWriter output)
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public void Write(object value, bool json)
    {
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
            return;
        }
        Render(CreateConsole(output), JsonSerializer.SerializeToElement(value, JsonOptions));
    }

    internal static IAnsiConsole CreateConsole(TextWriter writer)
    {
        var terminal = ReferenceEquals(writer, Console.Out) && !Console.IsOutputRedirected
            || ReferenceEquals(writer, Console.Error) && !Console.IsErrorRedirected;
        var color = terminal && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
        return AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = color ? AnsiSupport.Detect : AnsiSupport.No,
            ColorSystem = color ? ColorSystemSupport.Detect : ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer)
        });
    }

    private static void Render(IAnsiConsole console, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            var rows = value.EnumerateArray().ToArray();
            if (rows.Length == 0) { console.WriteLine("(none)"); return; }
            if (rows[0].ValueKind != JsonValueKind.Object)
            {
                foreach (var row in rows) console.WriteLine(Format(row));
                return;
            }
            var columns = rows[0].EnumerateObject().Select(p => p.Name).ToArray();
            var table = new Table().Border(TableBorder.Rounded);
            foreach (var column in columns) table.AddColumn(new TableColumn(new Text(column)));
            foreach (var row in rows)
                table.AddRow(columns.Select(column => new Text(Format(row.GetProperty(column)))).ToArray());
            console.Write(table);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumn("Field").AddColumn("Value");
            foreach (var property in value.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Array))
                table.AddRow(new Text(property.Name), new Text(Format(property.Value)));
            console.Write(table);
            foreach (var property in value.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array))
            {
                console.WriteLine(property.Name);
                Render(console, property.Value);
            }
        }
        else console.WriteLine(Format(value));
    }

    private static string Format(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "—",
        JsonValueKind.Number when value.TryGetDecimal(out var amount) => amount.ToString("0.############################", CultureInfo.InvariantCulture),
        JsonValueKind.String => value.GetString() ?? "",
        _ => value.ToString()
    };
}
