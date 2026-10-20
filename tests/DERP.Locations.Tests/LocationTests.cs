namespace DERP.Locations.Tests;

public sealed class LocationTests
{
    [Test]
    public void Location_has_stable_identity_and_normalized_code_and_name()
    {
        var location = new Location(" acme-001 ", " ACME Inc. ");
        Assert.Multiple(() =>
        {
            Assert.That(location.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(location.Code, Is.EqualTo("ACME-001"));
            Assert.That(location.Name, Is.EqualTo("ACME Inc."));
            Assert.That(location.IsActive, Is.True);
        });
        location.Rename(" ACME Corporation ");
        Assert.Multiple(() =>
        {
            Assert.That(location.Name, Is.EqualTo("ACME Corporation"));
            Assert.That(location.Code, Is.EqualTo("ACME-001"));
        });
    }

    [Test]
    public void Code_can_be_changed_without_changing_the_surrogate_key()
    {
        var location = new Location("ACME", "ACME");
        var id = location.Id;
        location.ChangeCode(" new-001 ");
        Assert.Multiple(() =>
        {
            Assert.That(location.Code, Is.EqualTo("NEW-001"));
            Assert.That(location.Id, Is.EqualTo(id));
            Assert.Throws<ArgumentException>(() => location.ChangeCode(" "));
        });
        Assert.That(location.Code, Is.EqualTo("NEW-001"));
    }

    [Test]
    public void Default_code_is_pending_until_insert_and_can_be_overridden()
    {
        var location = new Location("ACME");
        Assert.Multiple(() =>
        {
            Assert.That(location.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(location.Code, Is.Empty);
        });
        location.ChangeCode("acme-001");
        Assert.That(location.Code, Is.EqualTo("ACME-001"));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("ACME 001")]
    [TestCase("-ACME")]
    [TestCase("ACME/001")]
    [TestCase("ÄCME")]
    public void Invalid_codes_are_rejected(string code) =>
        Assert.Throws<ArgumentException>(() => new Location(code, "ACME"));

    [Test]
    public void Null_required_values_are_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new Location(null!, "ACME"));
            Assert.Throws<ArgumentNullException>(() => new Location("ACME", null!));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Blank_names_are_rejected(string name) =>
        Assert.Throws<ArgumentException>(() => new Location("ACME", name));

    [Test]
    public void Maximum_lengths_are_accepted_and_excess_lengths_are_rejected()
    {
        var location = new Location(new string('A', 50), new string('N', 200));
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => new Location(new string('A', 51), "ACME"));
            Assert.Throws<ArgumentException>(() => location.Rename(new string('N', 201)));
        });
    }

    [Test]
    public void Location_can_be_deactivated_and_reactivated_without_changing_identity()
    {
        var location = new Location("ACME", "ACME");
        var id = location.Id;
        location.Deactivate();
        Assert.That(location.IsActive, Is.False);
        location.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(location.IsActive, Is.True);
            Assert.That(location.Id, Is.EqualTo(id));
            Assert.That(location.Code, Is.EqualTo("ACME"));
        });
    }
}
