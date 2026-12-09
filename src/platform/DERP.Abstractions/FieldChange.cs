namespace DERP.Abstractions;

/// <summary>Distinguishes an omitted field from an explicitly supplied null. No persistence behavior.</summary>
public readonly record struct FieldChange<T>(bool IsSpecified, T Value)
{
    public static FieldChange<T> Set(T value) => new(true, value);
}
