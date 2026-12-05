using System.Text.Json;
using DERP.Data;

namespace DERP.Customers;

public sealed record CustomerAddressData(string Name, string Line1, string? Line2, string City, string Region, string PostalCode, string CountryCode)
{
    public CustomerAddressData Normalize()
    {
        static string Required(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max) throw new ArgumentException("Address fields are required and must fit their allowed lengths.");
            return value.Trim();
        }
        var country = Required(CountryCode, 2).ToUpperInvariant();
        if (country.Length != 2 || country.Any(c => c is < 'A' or > 'Z')) throw new ArgumentException("Use a two-letter country code.");
        var second = string.IsNullOrWhiteSpace(Line2) ? null : Required(Line2, 200);
        return new(Required(Name, 200), Required(Line1, 200), second, Required(City, 100), Required(Region, 100), Required(PostalCode, 30), country);
    }
}

public sealed class CustomerShipTo : Entity<Guid>
{
    private CustomerShipTo() { }
    public CustomerShipTo(Guid id, Guid customerId, string code, CustomerAddressData address)
    { if (id == Guid.Empty || customerId == Guid.Empty) throw new ArgumentException("Address/customer IDs are required."); Id = id; CustomerId = customerId; Update(code, address, true); }
    public Guid CustomerId { get; private set; }
    public string Code { get; private set; } = "";
    public string AddressJson { get; private set; } = "";
    public bool IsActive { get; private set; }
    public void Update(string code, CustomerAddressData address, bool active)
    { var key = Customer.NormalizeNumber(code); var json = JsonSerializer.Serialize(address.Normalize()); Code = key; AddressJson = json; IsActive = active; }
    public CustomerAddressData Address() => JsonSerializer.Deserialize<CustomerAddressData>(AddressJson)!;
}
public sealed class CustomerBillTo : Entity<Guid>
{
    private CustomerBillTo() { }
    public CustomerBillTo(Guid id, Guid customerId, string code, CustomerAddressData address)
    { if (id == Guid.Empty || customerId == Guid.Empty) throw new ArgumentException("Address/customer IDs are required."); Id = id; CustomerId = customerId; Update(code, address, true); }
    public Guid CustomerId { get; private set; }
    public string Code { get; private set; } = "";
    public string AddressJson { get; private set; } = "";
    public bool IsActive { get; private set; }
    public void Update(string code, CustomerAddressData address, bool active)
    { var key = Customer.NormalizeNumber(code); var json = JsonSerializer.Serialize(address.Normalize()); Code = key; AddressJson = json; IsActive = active; }
    public CustomerAddressData Address() => JsonSerializer.Deserialize<CustomerAddressData>(AddressJson)!;
}
