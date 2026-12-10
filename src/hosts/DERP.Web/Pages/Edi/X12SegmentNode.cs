using DERP.EDI;

namespace DERP.Web.Pages.Edi;

// Envelope structure is codec-validated. Transaction-specific loops require a schema;
// do not infer them from segment names in this generic viewer.
public sealed record X12SegmentNode(int Number, X12Segment Segment, List<X12SegmentNode> Children)
{
    public int NumberWidth { get; init; } = 3;
    public string DisplayNumber => Number.ToString($"D{NumberWidth}", System.Globalization.CultureInfo.InvariantCulture);

    public string Label => Segment.Tag switch
    {
        "ISA" => $"Interchange · {Segment.Elements[12]}",
        "GS" => $"Functional group · {Segment.Elements[0]} · {Segment.Elements[5]}",
        "ST" => $"Transaction · {Segment.Elements[0]} · {Segment.Elements[1]}",
        _ => Segment.Tag
    };

    public static IReadOnlyList<X12SegmentNode> Build(X12Document document)
    {
        var roots = new List<X12SegmentNode>();
        var numberWidth = Math.Max(3, document.Segments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
        var stack = new Stack<List<X12SegmentNode>>();
        stack.Push(roots);
        for (var i = 0; i < document.Segments.Count; i++)
        {
            var segment = document.Segments[i];
            var node = new X12SegmentNode(i + 1, segment, []) { NumberWidth = numberWidth };
            stack.Peek().Add(node);
            if (segment.Tag is "ISA" or "GS" or "ST") stack.Push(node.Children);
            else if (segment.Tag is "IEA" or "GE" or "SE") stack.Pop();
        }
        return roots;
    }
}
