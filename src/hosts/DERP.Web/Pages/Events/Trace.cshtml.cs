using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.Trace)]
public sealed class TraceModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.Trace);
