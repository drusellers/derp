using DERP.CLI;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class DatabaseCliTests
{
    [Test]
    public async Task Database_commands_never_fall_back_to_runtime_connection_or_actor_label()
    {
        var key = "ConnectionStrings__DerpMonitoring";
        var original = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, null);
            using var output = new StringWriter();
            using var error = new StringWriter();
            var cli = new CliApp(TextReader.Null, output, error);
            Assert.That(await cli.RunAsync(["database", "status", "--json", "--actor", "sa"]), Is.EqualTo(5));
            Assert.That(error.ToString(), Does.Contain("database_monitor_unconfigured"));
            Assert.That(await cli.RunAsync(["database", "status", "--connection", "not a database connection"]), Is.EqualTo(2));
            Assert.That(await cli.RunAsync(["database", "queries", "--include-text"]), Is.EqualTo(2));
            Assert.That(output.ToString(), Is.Empty);
            Assert.That(cli.GetReferenceJson(), Does.Not.Contain("\"database integrity run\"").And.Not.Contain("\"database terminate\""));
        }
        finally { Environment.SetEnvironmentVariable(key, original); }
    }
}
