using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Statement)]
public sealed class StatementModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<StatementDetails> panel)
    : DatabasePage<StatementDetails>(services, panel);
