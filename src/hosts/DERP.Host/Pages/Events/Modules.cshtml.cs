using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.Modules)]
public sealed class ModulesModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.Modules);
