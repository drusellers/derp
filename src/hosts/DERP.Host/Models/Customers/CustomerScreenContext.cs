using DERP.Customers;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Models.Customers;

// Resolved once per request. Rendering must not mutate this detached entity.
public sealed record CustomerScreenContext(Customer Customer) : ICustomerContext;
