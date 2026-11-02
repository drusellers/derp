using DERP.Customers;

namespace DERP.Web.Pages.MasterData.Customers;

public sealed class CustomerAddressInput
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? Version { get; set; }
    public bool ShipTo { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Line1 { get; set; } = "";
    public string? Line2 { get; set; }
    public string City { get; set; } = "";
    public string Region { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string CountryCode { get; set; } = "";

    public SaveCustomerAddress Request() => new(Id, Code,
        new(Name, Line1, Line2, City, Region, PostalCode, CountryCode), IsActive, Version);

    public static CustomerAddressInput From(Guid id, Guid version, string code, bool active, CustomerAddressData data) => new()
    {
        Id = id, Version = version, Code = code, IsActive = active,
        Name = data.Name, Line1 = data.Line1, Line2 = data.Line2, City = data.City,
        Region = data.Region, PostalCode = data.PostalCode, CountryCode = data.CountryCode
    };
}

public sealed record CustomerAddressEditor(Guid CustomerId, bool ShipTo, CustomerAddressInput Input, bool Existing, bool Expanded);
