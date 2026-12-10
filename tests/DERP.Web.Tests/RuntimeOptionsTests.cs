using DERP.Host.Runtime;
using Microsoft.Extensions.Configuration;

namespace DERP.Web.Tests;

public sealed class RuntimeOptionsTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] entries) =>
        new ConfigurationBuilder().AddInMemoryCollection(entries.ToDictionary(e => e.Key, e => e.Value)).Build();

    [TestCase("ui", false, true)]
    [TestCase("api", false, true)]
    [TestCase("scheduler,events", true, false)]
    [TestCase("all", true, true)]
    public void Roles_select_host_kind(string roles, bool events, bool http)
    {
        var options = RuntimeOptions.Read(Config(), "Development", roles);
        Assert.That(options.Roles.Contains("events"), Is.EqualTo(events));
        Assert.That(options.RequiresHttp, Is.EqualTo(http));
    }

    [TestCase("")] [TestCase("ui,")] [TestCase("html")] [TestCase("http")]
    [TestCase("ui,all")] [TestCase("unknown")]
    public void Invalid_roles_fail_before_hosting(string roles) =>
        Assert.Throws<ArgumentException>(() => RuntimeOptions.Read(Config(), "Development", roles));

    [Test]
    public void Default_is_all_only_in_development()
    {
        Assert.That(RuntimeOptions.Read(Config(), "Development").Roles, Is.EquivalentTo(RuntimeOptions.KnownRoles));
        Assert.Throws<ArgumentException>(() => RuntimeOptions.Read(Config(), "Production"));
    }

    [Test]
    public void Explicit_empty_role_arrays_do_not_fall_back_to_all()
    {
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            """{ "Runtime": { "Roles": [] } }"""))).Build();
        Assert.Throws<ArgumentException>(() => RuntimeOptions.Read(configuration, "Development"));
    }

    [Test]
    public void Highest_provider_replaces_array_instead_of_merging()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Runtime:Roles:0"] = "ui", ["Runtime:Roles:1"] = "api" })
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Runtime:Roles:0"] = "events" }).Build();
        Assert.That(RuntimeOptions.Read(configuration, "Development").Roles, Is.EquivalentTo(new[] { "events" }));
        Assert.That(RuntimeOptions.Read(configuration, "Development", "ui").Roles, Is.EquivalentTo(new[] { "ui" }));
    }

    [Test]
    public void Arguments_strip_convenience_syntax_without_losing_configuration()
    {
        var parsed = RuntimeArguments.Parse(["run", "--roles", " UI,ui,API ", "--urls", "http://localhost:9000"]);
        Assert.That(parsed.ConfigurationArgs, Is.EqualTo(new[] { "--urls", "http://localhost:9000" }));
        Assert.That(RuntimeOptions.Read(Config(), "Development", parsed.Roles).Roles, Is.EquivalentTo(new[] { "ui", "api" }));
        Assert.Throws<ArgumentException>(() => RuntimeArguments.Parse(["run", "--roles"]));
        Assert.Throws<ArgumentException>(() => RuntimeArguments.Parse(["--roles=ui", "--roles=api"]));
    }

    [Test]
    public void Operational_http_is_separate_and_context_is_frozen()
    {
        var options = RuntimeOptions.Read(Config(("Runtime:OperationalHttp:Enabled", "true")), "Production", "events");
        Assert.That(options.RequiresHttp, Is.True);
        var first = new RuntimeContext(options);
        var second = new RuntimeContext(options);
        Assert.That(first.InstanceId, Is.Not.EqualTo(second.InstanceId));
        Assert.That(first.HasRole("EVENTS"), Is.True);
        Assert.Throws<NotSupportedException>(() => ((ISet<string>)first.ActiveRoles).Add("api"));
    }
}
