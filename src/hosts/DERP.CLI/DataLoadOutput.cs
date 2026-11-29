using System.Globalization;
using DERP.DataLoader;
using Spectre.Console;

namespace DERP.CLI;

/// <summary>Human-facing data-load reports. Machine output stays on the existing JSON contract.</summary>
internal sealed class DataLoadOutput(TextWriter writer)
{
    private static readonly Style Success = Style.Parse("bold green");
    private static readonly Style Error = Style.Parse("bold red");
    private static readonly Style Heading = Style.Parse("bold cyan");
    private static readonly Style WarehouseFacility = Style.Parse("yellow");
    private static readonly Style Muted = Style.Parse("grey");
    private static readonly Style Count = Style.Parse("bold");

    // Text (not markup) keeps filenames, keys and diagnostic content literal.
    private static void Line(IAnsiConsole console, string text, Style style) =>
        console.Write(new Text(text + Environment.NewLine, style));
    public void Validation(DataSet data, string directory)
    {
        var console = CliOutput.CreateConsole(writer);
        Line(console, "Validation passed", Success);
        console.WriteLine();
        Line(console, $"{data.Company.Name} ({data.Company.Code}) · {data.Company.CurrencyCode} · format v1", Heading);
        Line(console, $"Directory: {directory}", Muted);
        console.WriteLine();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["company"] = 1, ["customers"] = data.Customers.Length, ["vendors"] = data.Vendors.Length,
            ["items"] = data.Items.Length, ["warehouses"] = data.Warehouses.Length, ["accounts"] = data.Accounts.Length,
            ["postingAccounts"] = data.PostingAccounts.Length, ["supplierItems"] = data.SupplierItems.Length
        };
        var table = new Table().Border(TableBorder.Rounded).BorderStyle(Muted)
            .AddColumn(new TableColumn(new Text("File", Heading)))
            .AddColumn(new TableColumn(new Text("Result", Heading)))
            .AddColumn(new TableColumn(new Text("Records", Heading)).RightAligned());
        foreach (var file in data.Files)
            table.AddRow(new Text(file.Path), new Text("OK", Success), new Text(counts[file.Type].ToString(CultureInfo.InvariantCulture), Count));
        console.Write(table);
        console.WriteLine();
        console.WriteLine("Manifest, field values, unique keys and dataset references are valid.");
        Line(console, "Offline validation only. No database was checked or changed.", Muted);
    }

    public void Result(LoadResult result, string directory, bool detailed = false)
    {
        var committed = result.Committed;
        var console = CliOutput.CreateConsole(writer);
        Line(console, committed ? "Load completed" : "Load preview", committed ? Success : Heading);
        console.WriteLine();
        Line(console, $"{result.Company.Name} ({result.Company.Code}) · {result.Company.CurrencyCode}", Heading);
        Line(console, $"Directory: {directory}", Muted);
        console.WriteLine($"Mode: {ModeLabel(result.Mode)} · Configuration scope: {ScopeLabel(result.Environment)}");
        console.WriteLine();

        var counts = new Table().Border(TableBorder.Rounded).BorderStyle(Muted)
            .AddColumn(new TableColumn(new Text("Data", Heading)));
        foreach (var label in committed
            ? new[] { "Inserted", "Updated", "Unchanged", "Skipped" }
            : new[] { "Insert", "Update", "Unchanged", "Skip" })
            counts.AddColumn(new TableColumn(new Text(label, Heading)).RightAligned());
        foreach (var row in result.Counts)
            counts.AddRow(new Text(TypeLabel(row.Type)), Number(row.Inserted, Success), Number(row.Updated, WarehouseFacility),
                Number(row.Unchanged, Muted), Number(row.Skipped, WarehouseFacility));
        counts.AddRow(new Text("Total", Heading), Number(result.Counts.Sum(c => c.Inserted), Success),
            Number(result.Counts.Sum(c => c.Updated), WarehouseFacility), Number(result.Counts.Sum(c => c.Unchanged), Muted),
            Number(result.Counts.Sum(c => c.Skipped), WarehouseFacility));
        console.Write(counts);

        var actionable = result.Changes.Where(c => c.Kind != ChangeKind.Unchanged).ToArray();
        console.WriteLine();
        if (actionable.Length == 0)
            Line(console, committed ? "No records changed." : "No changes to apply.", Success);
        else if (detailed)
        {
            Line(console, committed ? "Completed actions" : "Planned actions", Heading);
            var changes = new Table().Border(TableBorder.Rounded).BorderStyle(Muted)
                .AddColumn(new TableColumn(new Text("Action", Heading)))
                .AddColumn(new TableColumn(new Text("Data", Heading)))
                .AddColumn(new TableColumn(new Text("Public key", Heading)))
                .AddColumn(new TableColumn(new Text("Reason", Heading)));
            foreach (var row in actionable)
            {
                var (label, style) = row.Kind switch
                {
                    ChangeKind.Inserted => (committed ? "Inserted" : "Insert", Success),
                    ChangeKind.Updated => (committed ? "Updated" : "Update", WarehouseFacility),
                    _ => (committed ? "Skipped" : "Skip", WarehouseFacility)
                };
                var reason = row.Reason switch
                {
                    "already-exists" => "Already exists",
                    "not-found" => "Not found",
                    null => "—",
                    _ => row.Reason
                };
                changes.AddRow(new Text(label, style), new Text(TypeLabel(row.Type)), new Text(row.Key), new Text(reason, Muted));
            }
            console.Write(changes);
        }
        else Line(console, committed ? "Use --detailed for individual record results." : "Use --detailed for individual record changes.", Muted);

        console.WriteLine();
        Line(console, result.PostingReady ? "Posting accounts: ready" : "Posting accounts: incomplete",
            result.PostingReady ? Success : WarehouseFacility);
        var postings = new Table().Border(TableBorder.Rounded).BorderStyle(Muted)
            .AddColumn(new TableColumn(new Text("Configuration key", Heading)))
            .AddColumn(new TableColumn(new Text("Account", Heading)))
            .AddColumn(new TableColumn(new Text("Source scope", Heading)));
        foreach (var role in result.PostingAccounts)
            postings.AddRow(new Text(role.Key),
                new Text(role.AccountNumber ?? "Not configured", role.AccountId is null ? WarehouseFacility : Success),
                new Text(role.SourceEnvironment is null ? "—" : ScopeLabel(role.SourceEnvironment), Muted));
        console.Write(postings);
        if (!result.PostingReady)
            Line(console, "Missing posting mappings must be configured before posting transactions.", WarehouseFacility);
        console.WriteLine();
        Line(console, committed
            ? "Load committed successfully. All changes were saved atomically."
            : "Read-only preview. No changes committed; execution rechecks current data.", committed ? Success : WarehouseFacility);
    }

    private static Text Number(int value, Style style) =>
        new(value.ToString(CultureInfo.InvariantCulture), value == 0 ? Muted : style);
    private static string ScopeLabel(string scope) => scope.Length == 0 ? "global" : scope;
    private static string ModeLabel(LoadMode mode) => mode switch
    {
        LoadMode.InsertOnly => "insert-only",
        LoadMode.UpdateOnly => "update-only",
        _ => "upsert"
    };
    private static string TypeLabel(string type) => type switch
    {
        "customers" => "Customers", "vendors" => "Vendors", "items" => "Items", "warehouses" => "Warehouses",
        "accounts" => "GL accounts", "postingAccounts" => "Posting accounts", "supplierItems" => "Supplier items",
        _ => type
    };

    public void Failure(DataLoadException exception)
    {
        var console = CliOutput.CreateConsole(writer);
        var count = exception.Diagnostics.Length;
        Line(console, $"Validation failed · {count} {(count == 1 ? "issue" : "issues")}", Error);
        foreach (var file in exception.Diagnostics.GroupBy(d => d.File))
        {
            console.WriteLine();
            Line(console, file.Key, Heading);
            foreach (var diagnostic in file)
            {
                Line(console, $"  {diagnostic.Path}" + (diagnostic.Key is null ? "" : $" · {diagnostic.Key}"), WarehouseFacility);
                Line(console, $"    {diagnostic.Message} [{diagnostic.Code}]", Error);
            }
        }
        console.WriteLine();
        Line(console, "No changes committed. Fix the reported issues and retry.", Muted);
    }
}
