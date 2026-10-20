namespace DERP.Inventory.Tests;

public sealed class MeasurementProfileTests
{
    [Test]
    public void Packaged_profile_scopes_dimensions_and_gross_weight_to_stocking_quantity()
    {
        var item = new Item("Widget");
        Assert.That(item.MeasurementProfiles, Is.Empty);
        var profile = item.AddPackagedMeasurements(12m, 120m, 80m, 200m, LengthUnit.Millimeter, 450m, MassUnit.Gram);
        Assert.Multiple(() =>
        {
            Assert.That(profile.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(profile.ItemId, Is.EqualTo(item.Id));
            Assert.That(profile.Presentation, Is.EqualTo(ItemPresentation.Packaged));
            Assert.That(profile.Quantity, Is.EqualTo(12m));
            Assert.That(profile.BoundingVolume, Is.EqualTo(1920000m));
            Assert.That(profile.BoundingVolumeUnit, Is.EqualTo(VolumeUnit.CubicMillimeter));
            Assert.That(profile.BoundingVolumeIn(VolumeUnit.CubicCentimeter), Is.EqualTo(1920m));
            Assert.That(profile.BoundingVolumeIn(VolumeUnit.CubicMeter), Is.EqualTo(0.00192m));
            Assert.That(profile.WeightIn(MassUnit.Kilogram), Is.EqualTo(0.45m));
        });
        Assert.Throws<InvalidOperationException>(() =>
            item.AddPackagedMeasurements(12m, 1m, 1m, 1m, LengthUnit.Inch, 1m, MassUnit.Pound));
        item.AddPackagedMeasurements(1m, 1m, 1m, 1m, LengthUnit.Inch, 1m, MassUnit.Pound);
        item.RemoveMeasurementProfile(profile.Id);
        Assert.That(item.MeasurementProfiles, Has.Count.EqualTo(1));
    }

    [Test]
    public void Imperial_measurements_convert_with_cubed_length_factor()
    {
        var profile = new Item("Widget").AddPackagedMeasurements(1m, 2m, 3m, 4m, LengthUnit.Inch, 1m, MassUnit.Pound);
        Assert.Multiple(() =>
        {
            Assert.That(profile.BoundingVolumeUnit, Is.EqualTo(VolumeUnit.CubicInch));
            Assert.That(profile.BoundingVolumeIn(VolumeUnit.CubicMillimeter), Is.EqualTo(393289.536m));
            Assert.That(profile.WeightIn(MassUnit.Gram), Is.EqualTo(453.59237m));
            Assert.That(MeasurementUnits.ConvertLength(1m, LengthUnit.Foot, LengthUnit.Inch), Is.EqualTo(12m));
            Assert.That(MeasurementUnits.ConvertMass(1m, MassUnit.Pound, MassUnit.Ounce), Is.EqualTo(16m));
            Assert.That(MeasurementUnits.ConvertVolume(1m, VolumeUnit.CubicFoot, VolumeUnit.CubicInch), Is.EqualTo(1728m));
        });
    }

    [Test]
    public void Measurement_updates_are_atomic_and_volume_is_not_stored()
    {
        var profile = new Item("Widget").AddPackagedMeasurements(1m, 1m, 2m, 3m, LengthUnit.Meter, 1m, MassUnit.Kilogram);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            profile.ChangeMeasurements(10m, 20m, 30m, LengthUnit.Millimeter, 0m, MassUnit.Gram));
        Assert.That(profile.BoundingVolume, Is.EqualTo(6m));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            profile.ChangeMeasurements(10m, 20m, 30m, (LengthUnit)99, 1m, MassUnit.Gram));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            profile.ChangeMeasurements(10m, 20m, 30m, LengthUnit.Meter, 1m, (MassUnit)99));
        Assert.That(profile.DimensionUnit, Is.EqualTo(LengthUnit.Meter));
        profile.ChangeMeasurements(10m, 20m, 30m, LengthUnit.Centimeter, 2m, MassUnit.Kilogram);
        Assert.That(profile.BoundingVolume, Is.EqualTo(6000m));
        Assert.That(profile.BoundingVolumeUnit, Is.EqualTo(VolumeUnit.CubicCentimeter));
    }

    [Test]
    public void Invalid_measurements_and_quantities_are_rejected_without_adding_profiles()
    {
        var item = new Item("Widget");
        foreach (var value in new[] { 0m, -1m, 0.00001m, 1000000m })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => item.AddPackagedMeasurements(1m, value, 1m, 1m, LengthUnit.Meter, 1m, MassUnit.Gram));
            Assert.Throws<ArgumentOutOfRangeException>(() => item.AddPackagedMeasurements(1m, 1m, value, 1m, LengthUnit.Meter, 1m, MassUnit.Gram));
            Assert.Throws<ArgumentOutOfRangeException>(() => item.AddPackagedMeasurements(1m, 1m, 1m, value, LengthUnit.Meter, 1m, MassUnit.Gram));
            Assert.Throws<ArgumentOutOfRangeException>(() => item.AddPackagedMeasurements(1m, 1m, 1m, 1m, LengthUnit.Meter, value, MassUnit.Gram));
        }
        foreach (var quantity in new[] { 0m, -1m, 0.00001m, 1000000000000000m })
            Assert.Throws<ArgumentOutOfRangeException>(() => item.AddPackagedMeasurements(quantity, 1m, 1m, 1m, LengthUnit.Meter, 1m, MassUnit.Gram));
        Assert.That(item.MeasurementProfiles, Is.Empty);
    }

    [Test]
    public void Largest_supported_measurements_have_representable_volume_in_every_unit()
    {
        var profile = new Item("Widget").AddPackagedMeasurements(1m, 999999.9999m, 999999.9999m, 999999.9999m,
            LengthUnit.Foot, 999999.9999m, MassUnit.Pound);
        foreach (var unit in Enum.GetValues<VolumeUnit>())
            Assert.That(profile.BoundingVolumeIn(unit), Is.GreaterThan(0m));
    }

    [Test]
    public void All_units_convert_to_themselves_and_reject_unknown_units()
    {
        foreach (var unit in Enum.GetValues<LengthUnit>())
            Assert.That(MeasurementUnits.ConvertLength(12m, unit, unit), Is.EqualTo(12m));
        foreach (var unit in Enum.GetValues<MassUnit>())
            Assert.That(MeasurementUnits.ConvertMass(12m, unit, unit), Is.EqualTo(12m));
        foreach (var unit in Enum.GetValues<VolumeUnit>())
            Assert.That(MeasurementUnits.ConvertVolume(12m, unit, unit), Is.EqualTo(12m));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementUnits.ConvertLength(1m, LengthUnit.Meter, (LengthUnit)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementUnits.ConvertMass(1m, MassUnit.Gram, (MassUnit)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasurementUnits.ConvertVolume(1m, VolumeUnit.CubicMeter, (VolumeUnit)99));
    }
}
