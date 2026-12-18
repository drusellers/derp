using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Migrations)]
public sealed class MigrationsModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<MigrationSnapshot> panel)
    : DatabasePage<MigrationSnapshot>(services, panel);
