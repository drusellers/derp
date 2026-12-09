namespace DERP.CLI.Tests;

public sealed partial class CliPostgresTests
{
    [Test]
    public async Task Journal_lifecycle_commands_retain_receipts_and_reversal_links_with_stable_replay()
    {
        await Accounts();
        var journal = await Import("2026-08-01", 10, post: false);
        var id = journal.GetProperty("id").GetString()!;
        var validated = await Ok("gl", "journal", "mark-validated", id, "--command-id", Guid.NewGuid().ToString(),
            "--version", journal.GetProperty("version").GetString()!);
        Assert.That(validated.GetProperty("resultStatus").GetString(), Is.EqualTo("Validated"));
        var postId = Guid.NewGuid().ToString();
        var version = validated.GetProperty("resultingVersion").GetString()!;
        var posted = await Ok("gl", "journal", "post", id, "--command-id", postId, "--version", version);
        await Ok("gl", "journal", "post", id, "--command-id", postId, "--version", version);
        var reversalId = Guid.NewGuid().ToString(); var reverseCommand = Guid.NewGuid().ToString();
        for (var attempt = 0; attempt < 2; attempt++)
            await Ok("gl", "journal", "reverse", id, "--command-id", reverseCommand, "--version", posted.GetProperty("version").GetString()!,
                "--reversal-id", reversalId, "--date", "2026-08-02", "--reason", "Correct manual entry");
        var original = await Ok("gl", "journal", "show", id);
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("Posted"));
        Assert.That(original.GetProperty("displayStatus").GetString(), Is.EqualTo("Reversed"));
        Assert.That(original.GetProperty("reversalJournalId").GetString(), Is.EqualTo(reversalId));
        Assert.That((await Ok("gl", "journal", "history", id)).GetArrayLength(), Is.EqualTo(4));
        var other = await Import("2026-08-01", 10, post: false);
        var cancelled = await Ok("gl", "journal", "cancel", other.GetProperty("id").GetString()!, "--command-id", Guid.NewGuid().ToString(),
            "--version", other.GetProperty("version").GetString()!, "--reason", "Not required");
        Assert.That(cancelled.GetProperty("resultStatus").GetString(), Is.EqualTo("Cancelled"));
    }
}
