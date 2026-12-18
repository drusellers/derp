using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Activity)]
public sealed class ActivityModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<ActivitySnapshot> panel)
    : DatabasePage<ActivitySnapshot>(services, panel);
