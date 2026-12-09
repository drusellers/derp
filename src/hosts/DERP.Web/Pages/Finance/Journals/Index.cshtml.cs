using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Journals;

public sealed class IndexModel(GlDbContext db) : PageModel
{
    public const int PageSize = 50;
    [BindProperty(SupportsGet = true), EnumDataType(typeof(JournalEntryStatus))]
    public JournalEntryStatus? Status { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)]
    public int PageNumber { get; set; } = 1;
    public IReadOnlyList<JournalEntry> Journals { get; private set; } = [];
    public bool HasNext { get; private set; }
    public IReadOnlySet<Guid> ReversedIds { get; private set; } = new HashSet<Guid>();

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var query = db.JournalEntries.AsNoTracking();
        if (Status is not null) query = query.Where(j => j.Status == Status);
        var rows = await query.OrderByDescending(j => j.AccountingDate).ThenByDescending(j => j.Id)
            .Skip((PageNumber - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        HasNext = rows.Count > PageSize;
        Journals = rows.Take(PageSize).ToArray();
        var ids = Journals.Select(j => j.Id).ToArray();
        ReversedIds = (await db.JournalEntries.AsNoTracking().Where(j => j.ReversesJournalId != null && ids.Contains(j.ReversesJournalId.Value))
            .Select(j => j.ReversesJournalId!.Value).ToListAsync(ct)).ToHashSet();
    }
}
