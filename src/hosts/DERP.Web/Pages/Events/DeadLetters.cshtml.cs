using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Events;

namespace DERP.Web.Pages.Events;

[Screen(EventScreens.DeadLetters)]
public sealed class DeadLettersModel(ScreenComposer composer, IOperationAuthorizer authorizer) : EventPageModel(composer, authorizer, EventScreens.DeadLetters);
