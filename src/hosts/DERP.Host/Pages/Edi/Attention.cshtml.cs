using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Edi;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class AttentionModel(EdiWorkspaceOperations operations) : PageModel
{
    public IReadOnlyList<EdiAttentionRow> Rows { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Rows = await operations.Attention(ct);
}
