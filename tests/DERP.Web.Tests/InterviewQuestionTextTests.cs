using System.Text.Encodings.Web;
using DERP.FunctionalDesign;
using DERP.Web.Pages.FunctionalDesign;

namespace DERP.Web.Tests;

public sealed class InterviewQuestionTextTests
{
    [Test]
    public void Question_guidance_and_mapping_notes_are_separated_without_losing_content()
    {
        var text = InterviewQuestionText.Parse("Which rates?\r\n\r\nEnter `[]`.\r\n\r\n**Mapping notes:** Writes rates.\r\nRetains precision.");
        Assert.That(text.Title, Is.EqualTo("Which rates?"));
        Assert.That(text.Guidance, Is.EqualTo("Enter `[]`."));
        Assert.That(text.MappingNotes, Is.EqualTo("Writes rates.\nRetains precision."));
    }

    [Test]
    public void Every_shipped_question_has_a_human_heading_and_mapping_notes()
    {
        foreach (var definition in DesignCatalog.All)
        foreach (var question in definition.Questions)
        {
            var text = InterviewQuestionText.Parse(question.Markdown);
            Assert.That(text.Title, Is.Not.Empty, question.Id);
            Assert.That(text.Title, Does.Not.Contain("Mapping notes"), question.Id);
            Assert.That(text.MappingNotes, Is.Not.Empty, question.Id);
        }
    }

    [Test]
    public void Missing_mapping_notes_leave_all_guidance_intact()
    {
        Assert.That(InterviewQuestionText.Parse("Question?"), Is.EqualTo(new InterviewQuestionText("Question?", "", "")));
        Assert.That(InterviewQuestionText.Parse("Question?\n\nGuidance."), Is.EqualTo(new InterviewQuestionText("Question?", "Guidance.", "")));
    }

    [Test]
    public void Inline_formatting_encodes_html_in_plain_emphasized_and_code_text()
    {
        using var writer = new StringWriter();
        InterviewQuestionText.Inline("<script>alert(1)</script> **<b>bold</b>** `<img onerror=bad>`").WriteTo(writer, HtmlEncoder.Default);
        Assert.That(writer.ToString(), Is.EqualTo("&lt;script&gt;alert(1)&lt;/script&gt; <strong>&lt;b&gt;bold&lt;/b&gt;</strong> <code>&lt;img onerror=bad&gt;</code>"));
    }
}
