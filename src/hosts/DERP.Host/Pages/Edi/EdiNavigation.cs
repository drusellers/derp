namespace DERP.Web.Pages.Edi;

public static class EdiNavigation
{
    public const string OverviewPage = "/Edi/Index";
    public const string OverviewTitle = "EDI Management";
    public const string OverviewPermission = "ReadEdiDashboard";

    public static IReadOnlyList<(string Page, string Label, string? Permission)> Tabs { get; } =
    [
        (OverviewPage, "Overview", OverviewPermission),
        ("/Edi/Inbox", "Inbox", "ListEdiDocuments"),
        ("/Edi/Outbox", "Outbox", "ListEdiDocuments"),
        ("/Edi/Attention", "Attention queue", "ReadEdiAttentionQueue"),
        ("/Edi/Receive", "Receive document", "ReceiveEdiDocument"),
        ("/Edi/Partners/Index", "Trading partners", "ListEdiPartners")
    ];
}
