using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Table)]
public sealed class TableModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<TableDetails> panel)
    : DatabasePage<TableDetails>(services, panel);
