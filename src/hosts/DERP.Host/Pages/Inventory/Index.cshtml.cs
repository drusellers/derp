using DERP.Planning;
using DERP.Web.Processes;

namespace DERP.Web.Pages.Inventory;

public sealed class IndexModel(PlanningWorkspace workspace, InventoryPlanningInquiry inquiry,
    BulkProposalRefresh bulk, TimeProvider clock) : InventoryWorkspaceModel(workspace,inquiry,bulk,clock);
