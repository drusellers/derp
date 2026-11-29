namespace DERP.CLI.Tests;

public sealed partial class SalesCommandPostgresTests
{
    [Test]
    public async Task Shared_term_definition_UUID_allows_exact_replay_and_rejects_changed_payload()
    {
        var id = Id();
        var command = new[] { "terms", "create", "--id", id, "--code", "NET45", "--description", "Net 45", "--kind", "NetDays", "--days", "45" };
        var first = await Ok(command);
        var repeated = await Ok(command);
        Assert.That(first.GetProperty("id").GetString(), Is.EqualTo(id));
        Assert.That(repeated.GetProperty("version").GetString(), Is.EqualTo(first.GetProperty("version").GetString()));
        var changed = command.ToArray();
        changed[^1] = "60";
        Assert.That((await Run(changed)).Code, Is.Not.Zero);
        var empty = command.ToArray();
        empty[3] = Guid.Empty.ToString();
        Assert.That((await Run(empty)).Code, Is.Not.Zero);
    }
}
