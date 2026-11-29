namespace DERP.DataLoader.Tests;

public sealed class WarehouseAddressTests
{
    [Test]
    public async Task Warehouse_address_presence_is_explicit_and_normalized()
    {
        using var fixture = new DataFixture();
        var data = await new DataDirectoryReader().ReadAsync(fixture.Directory);
        Assert.That(data.Warehouses[0].AddressPresent, Is.True);
        Assert.That(data.Warehouses[0].Address!.CountryCode, Is.EqualTo("US"));
        Assert.That(data.Warehouses[1].AddressPresent, Is.False);
        fixture.Change("warehouses.json", n => n["items"]![0]!["address"] = null);
        data = await new DataDirectoryReader().ReadAsync(fixture.Directory);
        Assert.That(data.Warehouses[0].AddressPresent, Is.True);
        Assert.That(data.Warehouses[0].Address, Is.Null);
        fixture.Change("warehouses.json", n => n["items"]![0]!.AsObject().Remove("address"));
        Assert.That((await new DataDirectoryReader().ReadAsync(fixture.Directory)).Warehouses[0].AddressPresent, Is.False);
    }
    [Test]
    public void Partial_warehouse_address_has_actionable_source_diagnostics()
    {
        using var fixture = new DataFixture();
        fixture.Change("warehouses.json", n => n["items"]![0]!["address"]!.AsObject().Remove("postalCode"));
        var error = Assert.ThrowsAsync<DataLoadException>(() => new DataDirectoryReader().ReadAsync(fixture.Directory));
        Assert.That(error!.Diagnostics[0].File, Is.EqualTo("warehouses.json"));
        Assert.That(error.Diagnostics[0].Path, Does.Contain("address").And.Contain("postalCode"));
    }
}
