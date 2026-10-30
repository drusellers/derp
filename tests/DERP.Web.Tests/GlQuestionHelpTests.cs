using System.Net;
using System.Text.RegularExpressions;
using DERP.FunctionalDesign;
using DERP.Web.Pages.FunctionalDesign;

namespace DERP.Web.Tests;

public sealed class GlQuestionHelpTests
{
    [Test]
    public async Task Every_GL_question_links_to_a_real_section_on_the_shared_guide()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/functional-design/learn/general-ledger");
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var questions = DesignCatalog.All.SelectMany(d => d.Questions)
            .Where(q => q.Reference == "gl-account" || q.Binding == "chart-loaded").ToArray();
        Assert.That(questions.Select(GlQuestionHelp.Target).Distinct().ToArray(), Has.Length.EqualTo(6));
        foreach (var question in questions)
        {
            var target = GlQuestionHelp.Target(question);
            Assert.That(target, Is.Not.Null, question.Id);
            Assert.That(Regex.Matches(html, $"id=\"{target}\"").Count, Is.EqualTo(1), question.Id);
        }
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("AR 115").And.Contain("Tax Payable 5"));
            Assert.That(html, Does.Contain("No additional GL entry"));
            Assert.That(Regex.Match(html, "<main\\b[\\s\\S]*?</main>").Value, Does.Not.Contain("<form"));
        });
        foreach (var question in DesignCatalog.All.SelectMany(d => d.Questions)
                     .Where(q => q.Reference != "gl-account" && q.Binding != "chart-loaded"))
            Assert.That(GlQuestionHelp.Target(question), Is.Null, question.Id);
    }
}

public sealed partial class WebWriteTests
{
    [Test]
    public async Task GL_help_is_visible_for_unanswered_saved_and_conditional_questions()
    {
        var path = await Create("/functional-design", new()
        {
            ["CommandId"] = Guid.NewGuid().ToString(), ["SessionId"] = Guid.NewGuid().ToString(),
            ["Name"] = "GL learning links", ["DefinitionId"] = "sales-tax-and-posting", ["DefinitionVersion"] = "1"
        });
        var html = await Get(path);
        foreach (var target in new[] { "chart-of-accounts", "receivables", "revenue", "cash", "shipping-revenue", "tax-payable" })
            Assert.That(html, Does.Contain($"href=\"/functional-design/learn/general-ledger#{target}\""));
        var chartHelp = Regex.Match(html, """<a\b[^>]*href="/functional-design/learn/general-ledger#chart-of-accounts"[^>]*>""").Value;
        Assert.That(chartHelp, Does.Contain("target=\"_blank\"").And.Contain("rel=\"noopener\""));
        using (var saved = await Post(path + "?handler=Answer", new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Version"] = Hidden(html, "Input.Version"),
            ["Input.QuestionId"] = "chart-loaded", ["Input.Value"] = "true"
        })) await AssertRedirect(saved);
        html = await Get(path);
        Assert.That(html, Does.Contain("Saved answer for chart-loaded"));
        Assert.That(html, Does.Contain("href=\"/functional-design/learn/general-ledger#chart-of-accounts\""));
    }
}
