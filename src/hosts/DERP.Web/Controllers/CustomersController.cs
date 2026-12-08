using DERP.Abstractions;
using DERP.Customers;
using DERP.Web.Models.Customers;
using DERP.Web.UiComposition;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Controllers;

[DERP.Web.UiComposition.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Master)]
public sealed class CustomersController(CustomersDbContext db, IOperationAuthorizer authorizer) : Controller
{
    [HttpGet("/master-data/customers/{id:guid}", Name = "customer.detail")]
    [HttpGet("/master-data/customers/{id:guid}/detail")] // Existing bookmarks remain an alias of the same screen.
    [Screen(ScreenKeys.CustomerDetail)]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        using var context = UiDiagnostics.Start("context.resolve", ScreenKeys.CustomerDetail);
        try
        {
            if (!await authorizer.IsAllowed("ReadCustomer", id, ct)) return StatusCode(403);
            Customer? customer;
            using (UiDiagnostics.Start("db.customer.get", ScreenKeys.CustomerDetail))
                customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
            return customer is null ? NotFound() : View(new CustomerScreenContext(customer));
        }
        catch (Exception exception) { UiDiagnostics.Failed(context, exception); throw; }
    }
}
