using DERP.DatabaseAdministration;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;

namespace DERP.Web.Pages.Administration.Database;

[Screen(DatabaseScreens.Storage)]
public sealed class StorageModel(DatabaseWorkspaceServices services, DatabasePanelDefinition<StorageSnapshot> panel)
    : DatabasePage<StorageSnapshot>(services, panel);
