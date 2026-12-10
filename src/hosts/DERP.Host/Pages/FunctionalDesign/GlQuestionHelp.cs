using DERP.FunctionalDesign;

namespace DERP.Web.Pages.FunctionalDesign;

/// <summary>Presentation-only links shared by every questionnaire version.</summary>
public static class GlQuestionHelp
{
    public static string? Target(DesignQuestion question) => question.Binding switch
    {
        "chart-loaded" => "chart-of-accounts",
        "sales-ar" => "receivables",
        "sales-revenue" => "revenue",
        "sales-cash" => "cash",
        "sales-shipping" => "shipping-revenue",
        "sales-tax" => "tax-payable",
        _ => question.Reference == "gl-account" ? "chart-of-accounts" : null
    };
}
