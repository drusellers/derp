using DERP.Abstractions;
using DERP.Web.UserInterfaceManagement;
namespace DERP.Web.Pages.Administration.Runtime.Jobs.Executions;
[Screen("scheduling.executions")]
public sealed class IndexModel(ScreenComposer composer,IOperationAuthorizer authorizer) : SchedulingListPage(composer,authorizer,"scheduling.executions","scheduling.executions.read");
