using DERP.Planning;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Planning.Proposals;

public sealed class DetailsModel(PurchaseProposalOperations proposals) : WritePageModel
{
    public ProposalDetail? Detail { get; private set; }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        await TryWriteAsync(async () => Detail = await proposals.Detail(id, ct));
        return Page();
    }
}
