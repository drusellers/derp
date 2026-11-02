using System.ComponentModel.DataAnnotations;

namespace DERP.Web.Pages.MasterData.Customers;

public sealed class CustomerFinancialSettingsInput
{
    [Required, StringLength(50)] public string TermCode { get; set; } = "PREPAY";
    public decimal CreditLimit { get; set; }
    public Guid? Version { get; set; }
}
