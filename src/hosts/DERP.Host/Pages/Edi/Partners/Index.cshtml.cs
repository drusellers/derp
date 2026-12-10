using DERP.EdiIntegration;
using DERP.Vendors;
using DERP.Customers;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class IndexModel(PartnerOperations operations, VendorsDbContext vendors, CustomersDbContext customers) : PageModel
{
    public IReadOnlyList<PartnerEnrollment> Partners { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> VendorLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> CustomerLabels { get; private set; } = new Dictionary<Guid, string>();
    public async Task OnGetAsync(CancellationToken ct)
    {
        Partners = await operations.List(ct);
        var customerIds = Partners.Where(p => p.CustomerId != null).Select(p => p.CustomerId!.Value).ToArray();
        foreach (var id in customerIds) await operations.Require("ReadCustomer", id, ct);
        CustomerLabels = await customers.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Number + " · " + c.Name, ct);
        var ids = Partners.Where(p => p.VendorId != null).Select(p => p.VendorId!.Value).ToArray();
        foreach (var id in ids) await operations.Require("ReadVendor", id, ct);
        VendorLabels = await vendors.Vendors.AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Number + " · " + v.Name, ct);
    }
}
