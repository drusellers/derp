using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Overview)]
public sealed class IndexModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<DatabaseStatus> panel)
    : DatabasePage<DatabaseStatus>(services, panel);
