using DERP.EdiIntegration;
using DERP.Vendors;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class IndexModel(PartnerOperations operations, VendorsDbContext vendors) : PageModel
{
    public IReadOnlyList<PartnerEnrollment> Partners { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> VendorLabels { get; private set; } = new Dictionary<Guid, string>();
    public async Task OnGetAsync(CancellationToken ct)
    {
        Partners = await operations.List(ct);
        var ids = Partners.Where(p => p.VendorId != null).Select(p => p.VendorId!.Value).ToArray();
        foreach (var id in ids) await operations.Require("ReadVendor", id, ct);
        VendorLabels = await vendors.Vendors.AsNoTracking().Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Number + " · " + v.Name, ct);
    }
}
