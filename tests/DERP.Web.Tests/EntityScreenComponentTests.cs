using System.Text.Encodings.Web;
using DERP.Web.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.Tests;

public sealed class EntityScreenComponentTests
{
    private static TagHelperContext Context() => new(new(), new Dictionary<object, object>(), Guid.NewGuid().ToString("N"));
    private static TagHelperOutput Output(Func<Task<TagHelperContent>>? child = null) => new("entity-section", new(),
        (_, _) => child?.Invoke() ?? Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetHtmlContent("<p>Child content</p>")));
    private static string Html(TagHelperOutput output)
    {
        using var writer = new StringWriter(); output.WriteTo(writer, HtmlEncoder.Default); return writer.ToString();
    }
    [TestCase(EntityScreenTemplate.List, "list")]
    [TestCase(EntityScreenTemplate.Master, "master")]
    [TestCase(EntityScreenTemplate.Editor, "editor")]
    [TestCase(EntityScreenTemplate.Transaction, "transaction")]
    public void Template_families_have_stable_css_and_inspection_keys(EntityScreenTemplate template, string key)
    {
        var output = Output();
        new EntityScreenTagHelper { Template = template }.Process(Context(), output);
        Assert.That(Html(output), Does.Contain($"entity-screen--{key}").And.Contain($"data-screen-template=\"{key}\""));
    }

    [Test]
    public void Collection_actions_have_a_collection_specific_accessible_label()
    {
        var output = Output();
        new EntityActionsTagHelper { Label = "Customers actions" }.Process(Context(), output);
        Assert.That(Html(output), Does.Contain("aria-label=\"Customers actions\""));
    }

    [Test]
    public void Identity_encodes_record_values_and_keeps_one_semantic_heading()
    {
        var output = Output();
        new EntityIdentityTagHelper { Title = "<script>Record</script>", Identifier = "<id>", Kind = "Customer", Status = "Active" }.Process(Context(), output);
        var html = Html(output);
        Assert.That(html, Does.Contain("&lt;script&gt;Record&lt;/script&gt;").And.Not.Contain("<script>").And.Contain("data-region-key=\"identity\""));
        Assert.That(html.Split("<h1").Length - 1, Is.EqualTo(1));
    }
    [TestCase(EntitySectionKind.FieldGroup)]
    [TestCase(EntitySectionKind.MetricGroup)]
    [TestCase(EntitySectionKind.RelatedCollection)]
    [TestCase(EntitySectionKind.Timeline)]
    [TestCase(EntitySectionKind.Chart)]
    [TestCase(EntitySectionKind.Documents)]
    public async Task Section_patterns_are_semantic_presentation_and_duplicate_occurrences_have_unique_labels(EntitySectionKind kind)
    {
        var view = new ViewContext { HttpContext = new DefaultHttpContext() };
        var html = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var output = Output();
            await new EntitySectionTagHelper { Key = "general", Title = "<General>", Description = "<Help>", Kind = kind,
                Collapsible = true, ViewContext = view }.ProcessAsync(Context(), output);
            html.Add(Html(output));
        }
        Assert.That(html[0], Does.Contain("<details").And.Contain("<summary>").And.Contain("&lt;General&gt;").And.Contain("&lt;Help&gt;").And.Contain("Child content"));
        Assert.That(html[0], Does.Not.EqualTo(html[1]));
        Assert.That(html[0], Does.Contain("entity-section-general-1")); Assert.That(html[1], Does.Contain("entity-section-general-2"));
    }
    [TestCase(EntitySectionState.Empty)]
    [TestCase(EntitySectionState.Loading)]
    [TestCase(EntitySectionState.Error)]
    public async Task Explicit_states_do_not_render_ready_children_or_retrieve_data(EntitySectionState state)
    {
        var output = Output(() => throw new InvalidOperationException("Inactive content must not render."));
        await new EntitySectionTagHelper { Key = "state", Title = "State", State = state, StateMessage = "<state>" }.ProcessAsync(Context(), output);
        Assert.That(Html(output), Does.Contain("&lt;state&gt;").And.Not.Contain("Child content"));
        if (state == EntitySectionState.Loading) Assert.That(Html(output), Does.Contain("aria-busy=\"true\""));
    }
    [Test]
    public async Task Invisible_section_suppresses_children_without_becoming_an_authorization_layer()
    {
        var output = Output(() => throw new InvalidOperationException());
        await new EntitySectionTagHelper { Key = "hidden", Title = "Hidden", Visible = false }.ProcessAsync(Context(), output);
        Assert.That(Html(output), Is.Empty);
    }
}
