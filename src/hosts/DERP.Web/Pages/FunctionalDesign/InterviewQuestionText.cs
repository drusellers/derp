using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace DERP.Web.Pages.FunctionalDesign;

/// <summary>Presentation of the interview's question, guidance and mapping-note paragraphs.</summary>
public sealed record InterviewQuestionText(string Title, string Guidance, string MappingNotes)
{
    public static InterviewQuestionText Parse(string markdown)
    {
        const string marker = "**Mapping notes:**";
        var text = markdown.Replace("\r\n", "\n").Trim();
        var mappingStart = text.IndexOf(marker, StringComparison.Ordinal);
        var prompt = mappingStart < 0 ? text : text[..mappingStart].Trim();
        var titleEnd = prompt.IndexOf("\n\n", StringComparison.Ordinal);
        return new(titleEnd < 0 ? prompt : prompt[..titleEnd],
            titleEnd < 0 ? "" : prompt[(titleEnd + 2)..].Trim(),
            mappingStart < 0 ? "" : text[(mappingStart + marker.Length)..].Trim());
    }

    // Only the definition's inline emphasis/code syntax is supported. All text is HTML-encoded,
    // including literal HTML; saved answers are never interpreted as markup.
    public static IHtmlContent Inline(string text)
    {
        var html = new HtmlContentBuilder();
        var position = 0;
        foreach (Match match in Regex.Matches(text, @"`([^`\n]+)`|\*\*([^*\n]+)\*\*"))
        {
            html.Append(text[position..match.Index]);
            var tag = match.Groups[1].Success ? "code" : "strong";
            html.AppendHtml($"<{tag}>").Append(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).AppendHtml($"</{tag}>");
            position = match.Index + match.Length;
        }
        return html.Append(text[position..]);
    }
}
