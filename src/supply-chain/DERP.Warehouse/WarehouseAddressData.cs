namespace DERP.Warehouse;

/// <summary>Postal data for a physical origin; not a carrier-verified address.</summary>
public sealed record WarehouseAddressData(string Name, string Line1, string? Line2, string City,
    string Region, string PostalCode, string CountryCode)
{
    public WarehouseAddressData Normalize()
    {
        static string Required(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max || value.Any(char.IsControl))
                throw new ArgumentException("Complete the warehouse address using single-line fields within their allowed lengths.");
            return value.Trim();
        }
        var country = Required(CountryCode, 2).ToUpperInvariant();
        if (country.Length != 2 || country.Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException("Use a two-letter country code.");
        return new(Required(Name, 200), Required(Line1, 200),
            string.IsNullOrWhiteSpace(Line2) ? null : Required(Line2, 200),
            Required(City, 100), Required(Region, 100), Required(PostalCode, 30), country);
    }
}
