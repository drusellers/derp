namespace DERP.Inventory;

public enum LengthUnit { Millimeter, Centimeter, Meter, Inch, Foot }
public enum MassUnit { Gram, Kilogram, Ounce, Pound }
public enum VolumeUnit { CubicMillimeter, CubicCentimeter, CubicMeter, CubicInch, CubicFoot }

/// <summary>Physical measurement conversions, not item quantity/UOM schedules.</summary>
public static class MeasurementUnits
{
    public static decimal ConvertLength(decimal value, LengthUnit from, LengthUnit to) =>
        value * (Millimeters(from) / Millimeters(to));

    public static decimal ConvertMass(decimal value, MassUnit from, MassUnit to) =>
        value * (Grams(from) / Grams(to));

    public static decimal ConvertVolume(decimal value, VolumeUnit from, VolumeUnit to)
    {
        var ratio = Millimeters(VolumeLength(from)) / Millimeters(VolumeLength(to));
        return value * ratio * ratio * ratio;
    }

    internal static decimal Millimeters(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeter => 1m,
        LengthUnit.Centimeter => 10m,
        LengthUnit.Meter => 1000m,
        LengthUnit.Inch => 25.4m,
        LengthUnit.Foot => 304.8m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    internal static decimal Grams(MassUnit unit) => unit switch
    {
        MassUnit.Gram => 1m,
        MassUnit.Kilogram => 1000m,
        MassUnit.Ounce => 28.349523125m,
        MassUnit.Pound => 453.59237m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    internal static LengthUnit VolumeLength(VolumeUnit unit) => unit switch
    {
        VolumeUnit.CubicMillimeter => LengthUnit.Millimeter,
        VolumeUnit.CubicCentimeter => LengthUnit.Centimeter,
        VolumeUnit.CubicMeter => LengthUnit.Meter,
        VolumeUnit.CubicInch => LengthUnit.Inch,
        VolumeUnit.CubicFoot => LengthUnit.Foot,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static VolumeUnit CubicUnit(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimeter => VolumeUnit.CubicMillimeter,
        LengthUnit.Centimeter => VolumeUnit.CubicCentimeter,
        LengthUnit.Meter => VolumeUnit.CubicMeter,
        LengthUnit.Inch => VolumeUnit.CubicInch,
        LengthUnit.Foot => VolumeUnit.CubicFoot,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };
}
