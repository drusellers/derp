using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.Catalog)]
public sealed class CatalogModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.Catalog);
