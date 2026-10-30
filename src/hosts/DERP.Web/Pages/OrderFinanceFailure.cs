using DERP.Abstractions;

namespace DERP.Web.Pages;

public static class OrderFinanceFailure
{
    public static OperationFailure Describe(string operation, DecisionEvaluation evaluation) =>
        new("Accounting action blocked", operation, evaluation.Steps.Where(s => s.State == DecisionState.Failed)
            .Select(s => new OperationFailureReason(operation + "." + s.Id, s.Id switch
            {
                "permitted" => "You do not have permission to perform this accounting action.",
                "state" or "documents" => "The documents are not in the required draft or posted state. Review their current status before retrying.",
                "vendor" or "customer" => "The cash and invoice must belong to the order’s partner.",
                "date" when operation == "PostVendorInvoice" =>
                    "Invoice posting is blocked. Choose an accounting date on or after the invoice date and every matched purchase receipt’s accounting date.",
                "date" when operation == "PostVendorPayment" =>
                    "Payment posting is blocked. Choose an accounting date on or after the payment date.",
                "date" => "Choose an accounting or application date allowed by the document dates.",
                "value" when operation == "PostVendorInvoice" =>
                    "Invoice posting is blocked. Review the draft invoice; it must contain complete matched lines and a positive total.",
                "amount" => "Enter a positive amount within both the invoice and cash remaining balances.",
                "available" => "This cash is already assigned or applied elsewhere. Choose eligible cash for this order.",
                "payment" => "Choose posted cash for this order’s partner.",
                "values" => "Check the date, positive amount, reference and payment method required by this action.",
                "accounts" => "Review active posting-account configuration before retrying.",
                _ => "A required accounting check did not pass. Review the decision details before retrying."
            }, [])).ToArray());
}
