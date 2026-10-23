using DERP.PaymentTerms;

namespace DERP.Web.Pages;

public sealed record PaymentTermOverride(string OrderTermCode, IReadOnlyList<PaymentTerm> Terms);
