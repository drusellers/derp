namespace DERP.CLI.Tests;

[TestFixture, NonParallelizable]
public sealed class EventCommandTests
{
    [Test]
    public async Task Drain_help_is_available_without_database_or_consumer_grants()
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(["events", "drain", "--help"]);
        Assert.That(code, Is.Zero); Assert.That(output.ToString(), Does.Contain("--max-deliveries").And.Contain("--max-seconds"));
    }
    [Test]
    public async Task Event_catalog_and_module_metadata_support_local_JSON_format_without_connection_or_actor()
    {
        foreach (var path in new[] { new[] { "events", "catalog", "list" }, new[] { "events", "modules", "list" }, new[] { "events", "topology" } })
        {
            using var output = new StringWriter(); using var error = new StringWriter();
            Assert.That(await new CliApp(new StringReader(""), output, error).RunAsync([.. path, "--format", "json"]), Is.Zero, error.ToString());
            using var document = System.Text.Json.JsonDocument.Parse(output.ToString());
            Assert.That(document.RootElement.ValueKind, Is.AnyOf(System.Text.Json.JsonValueKind.Array, System.Text.Json.JsonValueKind.Object));
        }
    }

    [Test]
    public async Task Unconfigured_service_principal_denies_before_queue_access_even_when_optional_configuration_database_is_unavailable()
    {
        var prior = Environment.GetEnvironmentVariable("DERP_EVENTS_WORKER_OPERATIONS");
        try
        {
            Environment.SetEnvironmentVariable("DERP_EVENTS_WORKER_OPERATIONS", null);
            using var output = new StringWriter(); using var error = new StringWriter();
            var code = await new CliApp(new StringReader(""), output, error).RunAsync(["events", "drain", "--actor", "operator", "--connection", "Host=127.0.0.1;Port=1;Database=none;Timeout=1", "--json"]);
            Assert.That(code, Is.EqualTo(2)); Assert.That(error.ToString(), Does.Contain("Operation denied"));
        }
        finally { Environment.SetEnvironmentVariable("DERP_EVENTS_WORKER_OPERATIONS", prior); }
    }
}
