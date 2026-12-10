using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Learn;

public sealed class GlossaryModel : PageModel
{
    public sealed record Term(string Label, string Anchor);
    public sealed record GlossaryContent(string Html, IReadOnlyList<Term> Terms);
    private static readonly Lazy<GlossaryContent> CachedContent = new(Load);
    public GlossaryContent Glossary => CachedContent.Value;

    private static GlossaryContent Load()
    {
        using var stream = typeof(GlossaryModel).Assembly.GetManifestResourceStream("DERP.Web.glossary.md")
            ?? throw new InvalidOperationException("The canonical glossary resource is missing.");
        using var reader = new StreamReader(stream);
        var pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();
        var document = Markdown.Parse(reader.ReadToEnd(), pipeline);
        var terms = new List<Term>();
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        void Add(LeafBlock block, MarkdownObject? anchorTarget = null)
        {
            var label = string.Concat(block.Inline!.Descendants<LiteralInline>().Select(i => i.Content.ToString()));
            // GitHub-style fragments preserve the canonical document's existing cross-references.
            var anchor = Regex.Replace(label.ToLowerInvariant(), @"[^\p{L}\p{N}_\- ]", "").Replace(' ', '-');
            if (!anchors.Add(anchor)) throw new InvalidOperationException($"Duplicate glossary anchor: {anchor}");
            (anchorTarget ?? block).GetAttributes().Id = anchor;
            terms.Add(new(label, anchor));
        }
        foreach (var heading in document.Descendants<HeadingBlock>().Where(h => h.Level == 2)) Add(heading);
        // The composition vocabulary is a table, but each term is still independently linkable.
        foreach (var row in document.Descendants<TableRow>().Where(r => !r.IsHeader))
        {
            var cell = (TableCell)row[0];
            Add((LeafBlock)cell[0], cell);
        }
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (link.Url is not { } url || url.StartsWith('#') || Uri.TryCreate(url, UriKind.Absolute, out _)) continue;
            // Repository references remain real source links, never relative routes under /learn.
            link.Url = new Uri(new Uri("https://github.com/drusellers/derp/blob/main/docs/"), url).AbsoluteUri;
        }
        // Trusted, code-owned Markdown only; raw HTML is disabled and Razor renders labels normally.
        return new(document.ToHtml(pipeline), terms.OrderBy(t => t.Label, StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
