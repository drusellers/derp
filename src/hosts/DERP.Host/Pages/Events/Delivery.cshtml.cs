using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.Delivery)]
public sealed class DeliveryModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.Delivery);
