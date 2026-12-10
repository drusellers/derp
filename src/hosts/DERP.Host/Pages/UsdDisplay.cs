using System.Globalization;

namespace DERP.Web.Pages;

// The current ledger and sales freight model support USD only.
// Use an explicit culture so server locale cannot change the currency symbol.
public static class UsdDisplay
{
    public static string Amount(decimal value) => value.ToString("C2", CultureInfo.GetCultureInfo("en-US"));
    public static string UnitPrice(decimal value) => value.ToString("C4", CultureInfo.GetCultureInfo("en-US"));
}
