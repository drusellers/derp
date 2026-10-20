using DERP.Data;

namespace DERP.Inventory;

public enum ItemPresentation { Packaged }

/// <summary>Outer bounding dimensions and gross weight for a packaged quantity of an item.</summary>
public sealed class ItemMeasurementProfile : Entity<Guid>
{
    private ItemMeasurementProfile() { }

    internal ItemMeasurementProfile(Guid itemId, decimal quantity,
        decimal height, decimal width, decimal length, LengthUnit dimensionUnit,
        decimal weight, MassUnit weightUnit)
    {
        if (quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive and fit numeric(19,4) without rounding.");
        ChangeMeasurements(height, width, length, dimensionUnit, weight, weightUnit);
        Id = Guid.NewGuid();
        ItemId = itemId;
        Quantity = quantity;
    }

    public Guid ItemId { get; private set; }
    public ItemPresentation Presentation { get; private set; } = ItemPresentation.Packaged;
    /// <summary>Contents in the referenced item's immutable stocking unit, not a new quantity UOM.</summary>
    public decimal Quantity { get; private set; }
    public decimal Height { get; private set; }
    public decimal Width { get; private set; }
    public decimal Length { get; private set; }
    public LengthUnit DimensionUnit { get; private set; }
    public decimal Weight { get; private set; }
    public MassUnit WeightUnit { get; private set; }
    public decimal BoundingVolume => Height * Width * Length;
    public VolumeUnit BoundingVolumeUnit => MeasurementUnits.CubicUnit(DimensionUnit);

    public decimal BoundingVolumeIn(VolumeUnit unit) =>
        MeasurementUnits.ConvertVolume(BoundingVolume, BoundingVolumeUnit, unit);

    public decimal WeightIn(MassUnit unit) => MeasurementUnits.ConvertMass(Weight, WeightUnit, unit);

    /// <summary>Replace the complete measurement set; failed validation leaves the profile unchanged.</summary>
    public void ChangeMeasurements(decimal height, decimal width, decimal length,
        LengthUnit dimensionUnit, decimal weight, MassUnit weightUnit)
    {
        ValidateMeasurement(height, nameof(height));
        ValidateMeasurement(width, nameof(width));
        ValidateMeasurement(length, nameof(length));
        ValidateMeasurement(weight, nameof(weight));
        _ = MeasurementUnits.Millimeters(dimensionUnit);
        _ = MeasurementUnits.Grams(weightUnit);
        Height = height;
        Width = width;
        Length = length;
        DimensionUnit = dimensionUnit;
        Weight = weight;
        WeightUnit = weightUnit;
    }

    private static void ValidateMeasurement(decimal value, string name)
    {
        // Bounds also keep derived volume representable as decimal in every supported cubic UOM.
        if (value <= 0 || value > 999999.9999m || decimal.Round(value, 4) != value)
            throw new ArgumentOutOfRangeException(name, "Measurements must be positive and fit numeric(10,4) without rounding.");
    }
}
