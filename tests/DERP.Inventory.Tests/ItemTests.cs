namespace DERP.Inventory.Tests;

public sealed class ItemTests
{
    [Test]
    public void Item_has_uuid_and_pending_public_number_with_simple_defaults()
    {
        var item = new Item(" Widget ");
        Assert.Multiple(() =>
        {
            Assert.That(item.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(item.Number, Is.Empty);
            Assert.That(item.Name, Is.EqualTo("Widget"));
            Assert.That(item.Description, Is.Null);
            Assert.That(item.StandardPrice, Is.Zero);
        });
    }

    [Test]
    public void Public_number_is_normalized_and_editable_without_changing_uuid()
    {
        var item = new Item(" widget-001 ", "Widget", 12.3456m, " A widget ");
        var id = item.Id;
        item.ChangeNumber(" new_001 ");
        item.Rename(" Better widget ");
        item.ChangeDescription(" Updated ");
        item.ChangeStandardPrice(20m);
        Assert.Multiple(() =>
        {
            Assert.That(item.Id, Is.EqualTo(id));
            Assert.That(item.Number, Is.EqualTo("NEW_001"));
            Assert.That(item.Name, Is.EqualTo("Better widget"));
            Assert.That(item.Description, Is.EqualTo("Updated"));
            Assert.That(item.StandardPrice, Is.EqualTo(20m));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("-WIDGET")]
    [TestCase("WITH SPACE")]
    [TestCase("WIDGET/1")]
    [TestCase("ÄBC")]
    public void Invalid_public_numbers_are_rejected(string number) =>
        Assert.Throws<ArgumentException>(() => new Item(number, "Widget"));

    [TestCase("")]
    [TestCase(" ")]
    public void Blank_names_are_rejected(string name) =>
        Assert.Throws<ArgumentException>(() => new Item(name));

    [Test]
    public void Null_required_values_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new Item(null!));
            Assert.Throws<ArgumentNullException>(() => new Item(null!, "Widget"));
        });
    }

    [Test]
    public void Number_and_name_lengths_are_bounded()
    {
        var item = new Item(new string('A', 50), new string('N', 200));
        Assert.Multiple(() =>
        {
            Assert.That(item.Number.Length, Is.EqualTo(50));
            Assert.That(item.Name.Length, Is.EqualTo(200));
            Assert.Throws<ArgumentException>(() => item.ChangeNumber(new string('A', 51)));
            Assert.Throws<ArgumentException>(() => item.Rename(new string('N', 201)));
        });
    }

    [Test]
    public void Description_is_optional_and_can_be_cleared()
    {
        var item = new Item("Widget", description: " Description ");
        Assert.That(item.Description, Is.EqualTo("Description"));
        item.ChangeDescription(" ");
        Assert.That(item.Description, Is.Null);
        item.ChangeDescription(null);
        Assert.That(item.Description, Is.Null);
    }

    [Test]
    public void Price_must_fit_numeric_19_4_without_silent_rounding()
    {
        var item = new Item("Widget", 999999999999999.9999m);
        Assert.That(item.StandardPrice, Is.EqualTo(999999999999999.9999m));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => item.ChangeStandardPrice(-0.0001m));
            Assert.Throws<ArgumentOutOfRangeException>(() => item.ChangeStandardPrice(0.00001m));
            Assert.Throws<ArgumentOutOfRangeException>(() => item.ChangeStandardPrice(1000000000000000m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Item("Widget", -1m));
        });
        Assert.That(item.StandardPrice, Is.EqualTo(999999999999999.9999m));
    }
}
