namespace DERP.Warehouse.Tests;

public sealed class WarehouseTests
{
    [Test]
    public void Warehouse_has_stable_identity_and_normalized_code_and_name()
    {
        var warehouse = new WarehouseFacility(" acme-001 ", " ACME Inc. ");
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(warehouse.Code, Is.EqualTo("ACME-001"));
            Assert.That(warehouse.Name, Is.EqualTo("ACME Inc."));
            Assert.That(warehouse.IsActive, Is.True);
        });
        warehouse.Rename(" ACME Corporation ");
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(warehouse.Code, Is.EqualTo("ACME-001"));
        });
    }

    [Test]
    public void Code_can_be_changed_without_changing_the_surrogate_key()
    {
        var warehouse = new WarehouseFacility("ACME", "ACME");
        var id = warehouse.Id;
        warehouse.ChangeCode(" new-001 ");
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.Code, Is.EqualTo("NEW-001"));
            Assert.That(warehouse.Id, Is.EqualTo(id));
            Assert.Throws<ArgumentException>(() => warehouse.ChangeCode(" "));
        });
        Assert.That(warehouse.Code, Is.EqualTo("NEW-001"));
    }

    [Test]
    public void Default_code_is_pending_until_insert_and_can_be_overridden()
    {
        var warehouse = new WarehouseFacility("ACME");
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(warehouse.Code, Is.Empty);
        });
        warehouse.ChangeCode("acme-001");
        Assert.That(warehouse.Code, Is.EqualTo("ACME-001"));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("ACME 001")]
    [TestCase("-ACME")]
    [TestCase("ACME/001")]
    [TestCase("ÄCME")]
    public void Invalid_codes_are_rejected(string code) =>
        Assert.Throws<ArgumentException>(() => new WarehouseFacility(code, "ACME"));

    [Test]
    public void Null_required_values_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new WarehouseFacility(null!, "ACME"));
            Assert.Throws<ArgumentNullException>(() => new WarehouseFacility("ACME", null!));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Blank_names_are_rejected(string name) =>
        Assert.Throws<ArgumentException>(() => new WarehouseFacility("ACME", name));

    [Test]
    public void Maximum_lengths_are_accepted_and_excess_lengths_are_rejected()
    {
        var warehouse = new WarehouseFacility(new string('A', 50), new string('N', 200));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => new WarehouseFacility(new string('A', 51), "ACME"));
            Assert.Throws<ArgumentException>(() => warehouse.Rename(new string('N', 201)));
        });
    }

    [Test]
    public void Warehouse_can_be_deactivated_and_reactivated_without_changing_identity()
    {
        var warehouse = new WarehouseFacility("ACME", "ACME");
        var id = warehouse.Id;
        warehouse.Deactivate();
        Assert.That(warehouse.IsActive, Is.False);
        warehouse.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(warehouse.IsActive, Is.True);
            Assert.That(warehouse.Id, Is.EqualTo(id));
            Assert.That(warehouse.Code, Is.EqualTo("ACME"));
        });
    }
}
