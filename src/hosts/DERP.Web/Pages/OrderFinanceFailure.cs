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
                "accounts" when operation == "PostVendorInvoice" => "Review the control accounts and configure separate active Expense accounts for vendor-billed freight and nonrecoverable purchase tax. The invoice remains a draft.",
                "accounts" => "Review active posting-account configuration before retrying.",
                "charge_accounts" => "Tax payable or freight revenue posting accounts are missing or invalid for this invoice. Configure Tax payable as an active Liability account and Shipping revenue as an active Revenue account when charged. Each mapping must use a different account, distinct from receivables, sales revenue and cash. Save the settings, then return here and retry posting. The invoice remains a draft.",
                _ => "A required accounting check did not pass. Review the decision details before retrying."
            }, s.Id == "charge_accounts" && operation == "PostInvoice"
                ? [new RecoveryAction("Configure sales posting accounts", "/Settings/SalesPosting")]
                : s.Id == "accounts" && operation == "PostVendorInvoice"
                    ? [new RecoveryAction("Configure purchasing posting accounts", "/Settings/PurchasePosting"),
                       new RecoveryAction("Configure purchase invoice accounts", "/Settings/PurchaseInvoices")]
                    : s.Id == "accounts" && operation == "PostVendorPayment"
                        ? [new RecoveryAction("Configure purchasing posting accounts", "/Settings/PurchasePosting")]
                        : s.Id == "accounts" && operation == "PostReceipt"
                            ? [new RecoveryAction("Configure sales posting accounts", "/Settings/SalesPosting")]
                            : [])).ToArray());
}
