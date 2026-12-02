using System.Text.Encodings.Web;
using DERP.Web.TagHelpers;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.Tests;

public sealed class ExternalLinkTagHelperTests
{
    [TestCase("_blank")]
    [TestCase("_BLANK")]
    [TestCase("setup-help")]
    public void New_context_links_get_Lucide_icon_accessible_notice_and_noopener(string target)
    {
        var output = Render(target, "noreferrer");
        using var writer = new StringWriter();
        output.WriteTo(writer, HtmlEncoder.Default);
        var html = writer.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("class=\"external-link-icon\"").And.Contain("stroke=\"currentColor\""));
            Assert.That(html, Does.Contain("aria-hidden=\"true\"").And.Contain("focusable=\"false\""));
            Assert.That(html, Does.Contain("<span class=\"sr-only\"> (opens in a new tab)</span>"));
            Assert.That(html, Does.Contain("rel=\"noreferrer noopener\""));
            Assert.That(html, Does.Contain("Learn why"));
        });
    }

    [TestCase("_self")]
    [TestCase("_parent")]
    [TestCase("_top")]
    [TestCase("")]
    public void Existing_context_links_are_unchanged(string target)
    {
        var output = Render(target);
        Assert.That(output.PostContent.IsEmptyOrWhiteSpace, Is.True);
        Assert.That(output.Attributes.ContainsName("rel"), Is.False);
    }

    [Test]
    public void Existing_relationship_tokens_are_preserved_without_duplicate_noopener()
    {
        var output = Render("_blank", "nofollow noopener noreferrer");
        Assert.That(output.Attributes["rel"].Value, Is.EqualTo("nofollow noopener noreferrer"));
    }

    private static TagHelperOutput Render(string target, string? rel = null)
    {
        var attributes = new TagHelperAttributeList { { "target", target }, { "href", "/onboarding/learn" } };
        if (rel is not null) attributes.Add("rel", rel);
        var output = new TagHelperOutput("a", attributes,
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetContent("Learn why")));
        output.Content.SetContent("Learn why");
        new ExternalLinkTagHelper().Process(new TagHelperContext(new(), new Dictionary<object, object>(), "test"), output);
        return output;
    }
}
