using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Session)]
public sealed class SessionModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<SessionDetails> panel)
    : DatabasePage<SessionDetails>(services, panel);
