using System.ComponentModel.DataAnnotations;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Items;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(ItemMasterOperations masters) : PageModel
{
    [BindProperty(SupportsGet = true), StringLength(200)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<MasterRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var page = (await masters.List(new(51, (PageNumber - 1) * 50, Search), ct))
            .Select(a => new MasterRow(a.Id, a.Number, a.Name, null)).ToArray();
        Rows = page.Take(50).ToArray();
        HasNext = page.Length > 50;
    }
}
