using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Queries)]
public sealed class QueriesModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<StatementSnapshot> panel)
    : DatabasePage<StatementSnapshot>(services, panel);
