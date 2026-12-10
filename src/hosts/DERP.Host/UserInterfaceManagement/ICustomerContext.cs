using DERP.Customers;

namespace DERP.Web.UserInterfaceManagement;

/// <summary>Resolved, authorized customer capability; consumers treat the entity as read-only.</summary>
public interface ICustomerContext
{
    Customer Customer { get; }
}
