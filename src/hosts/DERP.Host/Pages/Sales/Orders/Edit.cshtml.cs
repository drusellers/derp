using System.ComponentModel.DataAnnotations;
using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Inventory;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Sales.Orders;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class EditModel(SalesDbContext db, InventoryDbContext inventory,
    WebBusinessOperations processes, IOperationAuthorizer authorizer) : WritePageModel
{
    [BindProperty] public SalesDraftInput Input { get; set; } = new();
    public sealed class SalesDraftInput
    {
        public Guid CommandId { get; set; }
        public Guid ExpectedVersion { get; set; }
        [Required] public DateOnly? Date { get; set; }
        [StringLength(50)] public string? CustomerReference { get; set; }
        public List<SalesDraftLineInput> Lines { get; set; } = [];
    }
    public sealed class SalesDraftLineInput
    {
        public Guid? Id { get; set; }
        [Required, StringLength(50)] public string ItemNumber { get; set; } = "";
        public decimal Quantity { get; set; } = 1;
        public decimal? Price { get; set; }
    }
    public string Number { get; private set; } = "";
    public bool Editable { get; private set; }
    public Guid OrderId { get; private set; }
    public IReadOnlyList<ItemChoice> Items { get; private set; } = [];
    public sealed record ItemChoice(Guid Id, string Number, string Name, string Unit, decimal Price);
    public IReadOnlyDictionary<string, string> ItemLabels { get; private set; } = new Dictionary<string, string>();
    private async Task<SalesOrder?> Load(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadOrder", id, ct)
            || !await authorizer.IsAllowed("SaveOrderDraft", id, ct)) throw new UnauthorizedAccessException();
        var order = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return null;
        OrderId = id; Number = order.Number;
        Editable = order.Status == OrderStatus.Draft;
        if (Editable)
        {
            if (!await authorizer.IsAllowed("ReadItem", Guid.Empty, ct)) throw new UnauthorizedAccessException();
            Items = await inventory.Items.AsNoTracking().OrderBy(i => i.Number).ThenBy(i => i.Id)
                .Select(i => new ItemChoice(i.Id, i.Number, i.Name, i.StockingUnit, i.StandardPrice)).ToListAsync(ct);
            foreach (var item in Items)
                if (!await authorizer.IsAllowed("ReadItem", item.Id, ct)) throw new UnauthorizedAccessException();
        }
        var itemIds = order.Lines.Select(l => l.ItemId).ToArray();
        ItemLabels = await inventory.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Number, i => i.Name, ct);
        return order;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var order = await Load(id, ct);
        if (order is null) return NotFound();
        if (!Editable) return RedirectToPage("./Details", new { id });
        var numbers = await inventory.Items.AsNoTracking().Where(i => order.Lines.Select(l => l.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number, ct);
        Input = new() { CommandId = Guid.NewGuid(), ExpectedVersion = order.Version, Date = order.OrderDate,
            CustomerReference = order.CustomerPurchaseOrderNumber,
            Lines = order.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesDraftLineInput
            { Id = l.Id, ItemNumber = numbers[l.ItemId], Quantity = l.Quantity, Price = l.UnitPrice }).ToList() };
        return Page();
    }

    // Stage rows without committing: all header/line changes are saved by one domain command.
    public async Task<IActionResult> OnPostRowsAsync(Guid id, int? remove, CancellationToken ct)
    {
        if (await Load(id, ct) is null) return NotFound();
        if (!Editable) return new ConflictObjectResult("Only draft orders can be edited. Reload the order.");
        if (remove is { } index && index >= 0 && index < Input.Lines.Count) Input.Lines.RemoveAt(index);
        else if (Input.Lines.Count < 100) Input.Lines.Add(new());
        foreach (var line in Input.Lines.Where(l => l.Id is null && l.Price is null))
            line.Price = Items.FirstOrDefault(i => i.Number == line.ItemNumber)?.Price;
        ModelState.Clear();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        var order = await Load(id, ct);
        if (order is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty || Input.Date is null) throw new ArgumentException("Reload the draft editor.");
            var lines = new List<DERP.OrderToCash.SalesDraftLine>();
            foreach (var line in Input.Lines)
            {
                var number = Item.NormalizeNumber(line.ItemNumber);
                var itemId = await inventory.Items.Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct)
                    ?? throw new ArgumentException("Item " + number + " was not found.");
                var price = line.Price ?? (line.Id is { } lineId
                    ? order.Lines.Single(l => l.Id == lineId).UnitPrice
                    : Items.Single(i => i.Id == itemId).Price);
                lines.Add(new(line.Id, itemId, line.Quantity, price));
            }
            await (await processes.Sales(false, ct)).SaveOrderDraft(
                Input.CommandId, id, Input.ExpectedVersion, Input.Date.Value, Input.CustomerReference, lines, ct);
        });
        return saved ? RedirectToPage("./Details", new { id }) : Page();
    }
}
