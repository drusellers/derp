using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Extensions)]
public sealed class ExtensionsModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<ExtensionSnapshot> panel)
    : DatabasePage<ExtensionSnapshot>(services, panel);
