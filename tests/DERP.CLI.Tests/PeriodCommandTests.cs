using System.Text.Json;

namespace DERP.CLI.Tests;

public sealed partial class CliPostgresTests
{
    [Test]
    public async Task Period_commands_setup_close_reopen_and_replay_with_structured_errors_and_history()
    {
        var command = Guid.NewGuid().ToString();
        await Ok("gl", "period", "create-year", "--year", "2028", "--command-id", command);
        await Ok("gl", "period", "create-year", "--year", "2028", "--command-id", command);
        var list = await Ok("gl", "period", "list", "--year", "2028");
        Assert.That(list.GetArrayLength(), Is.EqualTo(12));
        var january = list[0];
        var id = january.GetProperty("id").GetString()!;
        var version = january.GetProperty("version").GetString()!;
        Assert.That(january.GetProperty("status").GetString(), Is.EqualTo("Future"));
        await Ok("gl", "period", "open", id, "--version", version, "--reason", "Explicit opening", "--command-id", Guid.NewGuid().ToString());
        version = (await Ok("gl", "period", "show", id)).GetProperty("period").GetProperty("version").GetString()!;
        var close = Guid.NewGuid().ToString();
        await Ok("gl", "period", "close", id, "--version", version, "--reason", "Month reviewed", "--command-id", close);
        await Ok("gl", "period", "close", id, "--version", version, "--reason", "Month reviewed", "--command-id", close);
        var stale = await Run(["gl", "period", "reopen", id, "--version", version, "--reason", "Stale", "--command-id", Guid.NewGuid().ToString()]);
        Assert.That(stale.Code, Is.EqualTo(4));
        var show = await Ok("gl", "period", "show", id);
        Assert.That(show.GetProperty("period").GetProperty("status").GetString(), Is.EqualTo("Closed"));
        var nextVersion = show.GetProperty("period").GetProperty("version").GetString()!;
        await Ok("gl", "period", "reopen", id, "--version", nextVersion, "--reason", "Late correction", "--command-id", Guid.NewGuid().ToString());
        var history = await Ok("gl", "period", "history", "--year", "2028", "--limit", "2");
        Assert.That(history.GetArrayLength(), Is.EqualTo(2));
        Assert.That(history[0].GetProperty("reason").GetString(), Is.EqualTo("Late correction"));
        foreach (var action in new[] { "restrict", "close", "permanently-close" })
        {
            var current = (await Ok("gl", "period", "show", id)).GetProperty("period");
            await Ok("gl", "period", action, id, "--version", current.GetProperty("version").GetString()!,
                "--reason", "Reviewed transition", "--command-id", Guid.NewGuid().ToString());
        }
        var terminal = (await Ok("gl", "period", "show", id)).GetProperty("period");
        Assert.That(terminal.GetProperty("status").GetString(), Is.EqualTo("PermanentlyClosed"));
        var cannotReopen = await Run(["gl", "period", "reopen", id, "--version", terminal.GetProperty("version").GetString()!,
            "--reason", "Not allowed", "--command-id", Guid.NewGuid().ToString()]);
        Assert.That(cannotReopen.Code, Is.EqualTo(2));
        var human = await Run(["gl", "period", "list", "--year", "2028"], json: false);
        Assert.That(human.Code, Is.Zero);
        Assert.That(human.Output, Does.Contain("January 2028"));
        var bad = await Run(["gl", "period", "create-year", "--year", "0", "--command-id", Guid.NewGuid().ToString()]);
        Assert.That(bad.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(bad.Error).RootElement.GetProperty("error").GetString(), Does.Contain("Year"));
    }
}
