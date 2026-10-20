namespace DERP.EDI;

/// <summary>One ISA/IEA interchange. Element strings retain padding, empty values, composites and repetitions.</summary>
public sealed record X12Document
{
    public X12Separators Separators { get; init; } = new();
    public List<X12Segment> Segments { get; init; } = [];
}

public sealed record X12Separators
{
    public char Element { get; init; } = '*';
    public char Component { get; init; } = ':';
    public char Segment { get; init; } = '~';
    // Null for pre-00402 interchanges, where ISA11 is a standards identifier.
    public char? Repetition { get; init; } = '^';
}

public sealed record X12Segment(string Tag, List<string> Elements);

public sealed class X12Exception(string message) : FormatException(message);
