using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public sealed record Entry(NavigationLink Link, string? Description);
    public sealed record Section(string Id, string Title, IReadOnlyList<Entry> Entries);

    private static readonly (string Id, string Title, (string Destination, string Description)[] Entries)[] Sections =
    [
        ("presentation", "Presentation",
        [
            ("ui", "Browse screens, templates, and widgets, or configure workspace navigation."),
            ("work-as-roles", "See what each role is responsible for and which workspace it opens.")
        ]),
        ("accounting", "Accounting and billing",
        [
            ("payment-terms", "Set shared rules for when customer and vendor payments are due."),
            ("sales-posting", "Choose ledger accounts for sales invoices and customer receipts."),
            ("purchase-posting", "Choose ledger accounts for purchase receipts, vendor invoices, and payments."),
            ("purchase-invoices", "Choose expense accounts for freight and nonrecoverable tax on vendor invoices."),
            ("tax", "Maintain simulated sales tax rates, shipping taxability, and customer exemptions.")
        ]),
        ("shipping", "Shipping and freight",
        [
            ("ship-via", "Define delivery requirements for sales orders."),
            ("freight", "Maintain demo carriers, service levels, and freight charges."),
            ("fedex", "Manage FedEx test credentials. Live rates and labels are not connected.")
        ]),
        ("system", "System and integrations",
        [
            ("email", "Choose how outgoing mail is handled or delivered."),
            ("llm", "Manage AI provider connections, approved models, and profiles."),
            ("configuration", "Inspect effective configuration and where its values come from.")
        ])
    ];

    public IReadOnlyList<Section> Groups { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var links = (await navigation.Resolve()).All
            .Where(l => l.Destination.Category == "Configuration"
                && l.Destination.Id is not ("settings" or "ui-capabilities" or "screens" or "screen-templates" or "widgets" or "workspaces"))
            .ToDictionary(l => l.Destination.Id, StringComparer.Ordinal);
        var groups = new List<Section>();
        foreach (var section in Sections)
        {
            var entries = new List<Entry>();
            foreach (var (id, description) in section.Entries)
                if (links.Remove(id, out var link)) entries.Add(new(link, description));
            if (entries.Count > 0) groups.Add(new(section.Id, section.Title, entries));
        }

        if (links.Count > 0)
            groups.Add(new("other", "Other settings", links.Values.Select(link => new Entry(link, null)).ToArray()));
        Groups = groups;
    }
}
