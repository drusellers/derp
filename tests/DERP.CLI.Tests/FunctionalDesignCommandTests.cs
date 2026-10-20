using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.FunctionalDesign;

namespace DERP.CLI.Tests;

public sealed class FunctionalDesignParsingTests
{
    [TestCase("definitions")]
    [TestCase("definition", "sales-tax-and-posting")]
    [TestCase("definition", "email-sending")]
    [TestCase("graph", "ApplyDesign")]
    [TestCase("operations")]
    public async Task Catalog_and_graphs_are_offline(params string[] command)
    {
        var output = new StringWriter(); var error = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(["--connection", "", "--actor", "", "fdd", .. command]);
        Assert.That(code, Is.Zero, error.ToString()); Assert.That(output.ToString(), Is.Not.Empty);
    }
    [TestCase("create")]
    [TestCase("answer")]
    [TestCase("import")]
    [TestCase("apply")]
    public async Task Help_is_offline(string verb)
    { Assert.That(await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(["fdd", verb, "--help"]), Is.Zero); }
}

public sealed partial class SalesCommandPostgresTests
{
    [Test]
    public async Task FDD_CLI_exports_question_answer_markdown_and_applies_only_a_reviewed_plan()
    {
        await Ok("gl", "account", "create", "2200", "--name", "Sales tax", "--type", "Liability");
        var id = Id();
        await Ok("fdd", "create", "--id", id, "--command-id", Id(), "--name", "CLI setup", "--definition", "sales-tax-and-posting");
        var export = await Ok("fdd", "export", id);
        var markdown = export.GetString()!;
        Assert.That(markdown, Does.Contain("Which tax provider is intended?"));
        var values = new Dictionary<string, object>
        {
            ["intended-use"] = new[] { "sandbox" }, ["chart-loaded"] = true, ["receivables-account"] = "1100", ["revenue-account"] = "4000", ["cash-account"] = "1000",
            ["manual-shipping"] = false, ["tax-provider"] = "stub", ["stub-rates"] = new[] { new { jurisdiction = "TEST", taxType = "sales", rate = .05m } },
            ["shipping-taxable"] = true, ["tax-payable-account"] = "2200"
        };
        markdown = Regex.Replace(markdown, @"^```fdd-answer\r?\n([\s\S]*?)^```", match =>
        {
            var answer = JsonSerializer.Deserialize<DesignAnswer>(match.Groups[1].Value, DesignDocuments.Json)!;
            if (values.TryGetValue(answer.QuestionId, out var value)) answer = answer with { Value = JsonSerializer.SerializeToElement(value) };
            return "```fdd-answer\n" + JsonSerializer.Serialize(answer, DesignDocuments.Json) + "\n```";
        }, RegexOptions.Multiline);
        var imported = await Run(["fdd", "import", id, "--command-id", Id(), "--file", "-"], markdown);
        Assert.That(imported.Code, Is.Zero, imported.Error + imported.Output);
        var plan = await Ok("fdd", "preview", id);
        Assert.That(plan.GetProperty("canApply").GetBoolean(), Is.True);
        string[] args = ["fdd", "apply", id, "--command-id", Id(), "--version", plan.GetProperty("sessionVersion").GetString()!, "--fingerprint", plan.GetProperty("fingerprint").GetString()!];
        var applied = await Ok(args); var retry = await Ok(args);
        Assert.That(retry.GetProperty("version").GetString(), Is.EqualTo(applied.GetProperty("version").GetString()));
        Assert.That((await Ok("fdd", "show", id)).GetProperty("session").GetProperty("status").GetString(), Is.EqualTo("DatabaseConfigured"));
        Assert.That((await Ok("config", "get", "Sales:Accounts:TaxPayable")).GetProperty("value").GetString(), Is.EqualTo("2200"));
    }
}
