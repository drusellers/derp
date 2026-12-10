using DERP.Abstractions;

namespace DERP.Web.Pages;

/// <summary>Suggested business responsibility, never authorization or the recorded actor.</summary>
public static class OperationOwnership
{
    public static string? SelectedAction(object? model) => model switch
    {
        OrderToCash.Orders.DetailsModel order => order.Finance.Action ?? order.SelectedOperation.Action,
        ProcureToPay.Orders.DetailsModel order => order.Finance.Action ?? order.SelectedOperation.Action,
        OrderToCash.Invoices.DetailsModel invoice => invoice.SelectedOperation.Action,
        ProcureToPay.Invoices.DetailsModel invoice => invoice.SelectedOperation.Action,
        _ => null
    };

    public static ErpRole? ForPage(string? page, string? action = null)
    {
        var position = ProcessMap.ResolveAction(page, action);
        if (position is not null)
        {
            var purchasing = position.Definition.Id == "procure-to-pay";
            return ErpRoles.Get(position.CurrentStage switch
            {
                "schedule" => "planning",
                "goods" => "warehouse",
                "invoice" or "cash" or "apply" or "prepayment" => purchasing ? "payables" : "receivables",
                _ => purchasing ? "purchasing" : "sales"
            });
        }
        return page switch
        {
            "/FunctionalDesign/Index" or "/FunctionalDesign/Details" => ErpRoles.Get("setup"),
            "/Planning/Proposals/Index" => ErpRoles.Get("planning"),
            _ => null
        };
    }
}
