using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
namespace DERP.Web.Pages.Administration.Runtime.Jobs.Schedules;
[Screen("scheduling.schedules")]
public sealed class IndexModel(ScreenComposer composer,IOperationAuthorizer authorizer) : SchedulingListPage(composer,authorizer,"scheduling.schedules","scheduling.schedules.read");
