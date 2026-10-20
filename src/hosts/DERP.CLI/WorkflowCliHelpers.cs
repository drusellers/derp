using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;

namespace DERP.CLI;

public sealed partial class CliApp
{
    // Explicit host policy: this executable already grants trusted direct-database administration.
    // An operator-supplied audit label is NOT an IAM identity or a permission grant.
    private sealed class TrustedLocalWorkflowAuthorizer : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private static Option<Guid> CallerId(string name = "--id") => new(name) { Required = true, Description = "Nonempty caller UUID; retain and reuse with the same request/actor after an ambiguous result." };
    private static Guid Nonempty(Guid id) => id != Guid.Empty ? id : throw new ArgumentException("A nonempty UUID is required.");
    private static CommandResult PreviewResult(OperationPreview preview) => new(preview,
        preview.Evaluation.Outcome is "blocked" or "denied" or "rejected" ? 2 : 0);
    private static int Page(ParseResult p, Option<int> limit, Option<int> offset)
    {
        if (p.GetValue(limit) is < 1 or > 1000 || p.GetValue(offset) < 0)
            throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        return p.GetValue(limit);
    }
    private async Task<T[]> SelectionInput<T>(string path, CancellationToken ct)
    {
        var content = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
        var rows = JsonSerializer.Deserialize<T[]>(content, CliOutput.JsonOptions);
        if (rows is null || rows.Length == 0 || rows.Any(r => r is null))
            throw new ArgumentException("Supply a nonempty JSON array with no null entries.");
        return rows;
    }
}
