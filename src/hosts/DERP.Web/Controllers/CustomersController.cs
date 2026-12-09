using DERP.Web.Widgets.Customers;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Controllers;

[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Master)]
public sealed class CustomersController(CustomerContextAdapter contexts) : Controller
{
    [HttpGet("/master-data/customers/{id:guid}", Name = "customer.detail")]
    [HttpGet("/master-data/customers/{id:guid}/detail")]
    [Screen(CustomerScreens.Detail)]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        try { return View(await contexts.ResolveCustomer(id, ct)); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}
