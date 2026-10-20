namespace DERP.Vendors.Tests;

public sealed class VendorTests
{
    [Test]
    public void Vendor_has_stable_identity_and_normalized_number_and_name()
    {
        var vendor = new Vendor(" acme-001 ", " ACME Inc. ");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(vendor.Number, Is.EqualTo("ACME-001"));
            Assert.That(vendor.Name, Is.EqualTo("ACME Inc."));
            Assert.That(vendor.IsActive, Is.True);
            Assert.That(vendor.Email, Is.Null);
        });
        vendor.Rename(" ACME Corporation ");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(vendor.Number, Is.EqualTo("ACME-001"));
        });
    }

    [Test]
    public void Number_can_be_changed_without_changing_the_surrogate_key()
    {
        var vendor = new Vendor("ACME", "ACME");
        var id = vendor.Id;
        vendor.ChangeNumber(" new-001 ");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.Number, Is.EqualTo("NEW-001"));
            Assert.That(vendor.Id, Is.EqualTo(id));
            Assert.Throws<ArgumentException>(() => vendor.ChangeNumber(" "));
        });
        Assert.That(vendor.Number, Is.EqualTo("NEW-001"));
    }

    [Test]
    public void Default_number_is_pending_until_insert_and_can_be_overridden()
    {
        var vendor = new Vendor("ACME");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(vendor.Number, Is.Empty);
        });
        vendor.ChangeNumber("acme-001");
        Assert.That(vendor.Number, Is.EqualTo("ACME-001"));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("ACME 001")]
    [TestCase("-ACME")]
    [TestCase("ACME/001")]
    [TestCase("ÄCME")]
    public void Invalid_numbers_are_rejected(string number) =>
        Assert.Throws<ArgumentException>(() => new Vendor(number, "ACME"));

    [Test]
    public void Null_required_values_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new Vendor(null!, "ACME"));
            Assert.Throws<ArgumentNullException>(() => new Vendor("ACME", null!));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Blank_names_are_rejected(string name) =>
        Assert.Throws<ArgumentException>(() => new Vendor("ACME", name));

    [Test]
    public void Maximum_lengths_are_accepted_and_excess_lengths_are_rejected()
    {
        var vendor = new Vendor(new string('A', 50), new string('N', 200));
        vendor.UpdateContact(new string('C', 200), new string('e', 320), new string('1', 50));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => new Vendor(new string('A', 51), "ACME"));
            Assert.Throws<ArgumentException>(() => vendor.Rename(new string('N', 201)));
            Assert.Throws<ArgumentException>(() => vendor.UpdateContact(new string('C', 201), null, null));
            Assert.Throws<ArgumentException>(() => vendor.UpdateContact(null, new string('e', 321), null));
            Assert.Throws<ArgumentException>(() => vendor.UpdateContact(null, null, new string('1', 51)));
        });
    }

    [Test]
    public void Contact_details_are_trimmed_and_can_be_cleared()
    {
        var vendor = new Vendor("ACME", "ACME");
        vendor.UpdateContact(" Alice ", " Alice@example.com ", " +1 555 0100 ");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.ContactName, Is.EqualTo("Alice"));
            Assert.That(vendor.Email, Is.EqualTo("Alice@example.com"));
            Assert.That(vendor.Phone, Is.EqualTo("+1 555 0100"));
        });
        vendor.UpdateContact(" ", null, "\t");
        Assert.Multiple(() =>
        {
            Assert.That(vendor.ContactName, Is.Null);
            Assert.That(vendor.Email, Is.Null);
            Assert.That(vendor.Phone, Is.Null);
        });
    }

    [Test]
    public void Failed_contact_update_does_not_partially_change_vendor()
    {
        var vendor = new Vendor("ACME", "ACME");
        vendor.UpdateContact("Alice", "alice@example.com", "555");
        Assert.Throws<ArgumentException>(() =>
            vendor.UpdateContact("Bob", "bob@example.com", new string('1', 51)));
        Assert.Multiple(() =>
        {
            Assert.That(vendor.ContactName, Is.EqualTo("Alice"));
            Assert.That(vendor.Email, Is.EqualTo("alice@example.com"));
            Assert.That(vendor.Phone, Is.EqualTo("555"));
        });
    }

    [Test]
    public void Vendor_can_be_deactivated_and_reactivated_without_changing_identity()
    {
        var vendor = new Vendor("ACME", "ACME");
        var id = vendor.Id;
        vendor.Deactivate();
        Assert.That(vendor.IsActive, Is.False);
        vendor.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(vendor.IsActive, Is.True);
            Assert.That(vendor.Id, Is.EqualTo(id));
            Assert.That(vendor.Number, Is.EqualTo("ACME"));
        });
    }
}
