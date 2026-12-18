using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Locks)]
public sealed class LocksModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<LockSnapshot> panel)
    : DatabasePage<LockSnapshot>(services, panel);
