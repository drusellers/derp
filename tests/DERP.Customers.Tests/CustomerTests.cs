namespace DERP.Customers.Tests;

public sealed class CustomerTests
{
    [Test]
    public void Customer_has_stable_identity_and_normalized_number_and_name()
    {
        var customer = new Customer(" acme-001 ", " ACME Inc. ");
        Assert.Multiple(() =>
        {
            Assert.That(customer.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(customer.Number, Is.EqualTo("ACME-001"));
            Assert.That(customer.Name, Is.EqualTo("ACME Inc."));
            Assert.That(customer.IsActive, Is.True);
            Assert.That(customer.Email, Is.Null);
        });
        customer.Rename(" ACME Corporation ");
        Assert.Multiple(() =>
        {
            Assert.That(customer.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(customer.Number, Is.EqualTo("ACME-001"));
        });
    }

    [Test]
    public void Number_can_be_changed_without_changing_the_surrogate_key()
    {
        var customer = new Customer("ACME", "ACME");
        var id = customer.Id;
        customer.ChangeNumber(" new-001 ");
        Assert.Multiple(() =>
        {
            Assert.That(customer.Number, Is.EqualTo("NEW-001"));
            Assert.That(customer.Id, Is.EqualTo(id));
            Assert.Throws<ArgumentException>(() => customer.ChangeNumber(" "));
        });
        Assert.That(customer.Number, Is.EqualTo("NEW-001"));
    }

    [Test]
    public void Default_number_is_pending_until_insert_and_can_be_overridden()
    {
        var customer = new Customer("ACME");
        Assert.Multiple(() =>
        {
            Assert.That(customer.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(customer.Number, Is.Empty);
        });
        customer.ChangeNumber("acme-001");
        Assert.That(customer.Number, Is.EqualTo("ACME-001"));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("ACME 001")]
    [TestCase("-ACME")]
    [TestCase("ACME/001")]
    [TestCase("ÄCME")]
    public void Invalid_numbers_are_rejected(string number) =>
        Assert.Throws<ArgumentException>(() => new Customer(number, "ACME"));

    [Test]
    public void Null_required_values_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new Customer(null!, "ACME"));
            Assert.Throws<ArgumentNullException>(() => new Customer("ACME", null!));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Blank_names_are_rejected(string name) =>
        Assert.Throws<ArgumentException>(() => new Customer("ACME", name));

    [Test]
    public void Maximum_lengths_are_accepted_and_excess_lengths_are_rejected()
    {
        var customer = new Customer(new string('A', 50), new string('N', 200));
        customer.UpdateContact(new string('C', 200), new string('e', 320), new string('1', 50));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => new Customer(new string('A', 51), "ACME"));
            Assert.Throws<ArgumentException>(() => customer.Rename(new string('N', 201)));
            Assert.Throws<ArgumentException>(() => customer.UpdateContact(new string('C', 201), null, null));
            Assert.Throws<ArgumentException>(() => customer.UpdateContact(null, new string('e', 321), null));
            Assert.Throws<ArgumentException>(() => customer.UpdateContact(null, null, new string('1', 51)));
        });
    }

    [Test]
    public void Contact_details_are_trimmed_and_can_be_cleared()
    {
        var customer = new Customer("ACME", "ACME");
        customer.UpdateContact(" Alice ", " Alice@example.com ", " +1 555 0100 ");
        Assert.Multiple(() =>
        {
            Assert.That(customer.ContactName, Is.EqualTo("Alice"));
            Assert.That(customer.Email, Is.EqualTo("Alice@example.com"));
            Assert.That(customer.Phone, Is.EqualTo("+1 555 0100"));
        });
        customer.UpdateContact(" ", null, "\t");
        Assert.Multiple(() =>
        {
            Assert.That(customer.ContactName, Is.Null);
            Assert.That(customer.Email, Is.Null);
            Assert.That(customer.Phone, Is.Null);
        });
    }

    [Test]
    public void Failed_contact_update_does_not_partially_change_customer()
    {
        var customer = new Customer("ACME", "ACME");
        customer.UpdateContact("Alice", "alice@example.com", "555");
        Assert.Throws<ArgumentException>(() =>
            customer.UpdateContact("Bob", "bob@example.com", new string('1', 51)));
        Assert.Multiple(() =>
        {
            Assert.That(customer.ContactName, Is.EqualTo("Alice"));
            Assert.That(customer.Email, Is.EqualTo("alice@example.com"));
            Assert.That(customer.Phone, Is.EqualTo("555"));
        });
    }

    [Test]
    public void Customer_can_be_deactivated_and_reactivated_without_changing_identity()
    {
        var customer = new Customer("ACME", "ACME");
        var id = customer.Id;
        customer.Deactivate();
        Assert.That(customer.IsActive, Is.False);
        customer.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(customer.IsActive, Is.True);
            Assert.That(customer.Id, Is.EqualTo(id));
            Assert.That(customer.Number, Is.EqualTo("ACME"));
        });
    }
}
