using System.Text.Json;
using DERP.Web.Mcp;
using Microsoft.AspNetCore.Mvc.RazorPages;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DERP.Web.Pages.Setup;

public sealed class McpModel(IEnumerable<McpServerTool> registeredTools, IWebHostEnvironment environment) : PageModel
{
    private static readonly JsonSerializerOptions SchemaFormatting = new() { WriteIndented = true };

    public bool TransportEnabled { get; private set; }
    public bool HasRegisteredTools { get; private set; }
    public string? Search { get; private set; }
    public IReadOnlyList<ReferenceOrganization.Section<Tool>> Sections { get; private set; } = [];

    public void OnGet(string? q)
    {
        Search = q?.Trim();
        var tools = registeredTools.Select(tool => (Item: tool.ProtocolTool, Placement: Place(tool))).ToArray();
        HasRegisteredTools = tools.Length > 0;
        TransportEnabled = HasRegisteredTools && environment.IsDevelopment();
        Sections = ReferenceOrganization.Group(tools
            .Where(entry => string.IsNullOrEmpty(Search)
                || entry.Placement.Matches(Search)
                || entry.Item.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || entry.Item.Description?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(entry => entry.Item.Name, StringComparer.Ordinal));
    }

    private static ReferenceOrganization.Placement Place(McpServerTool tool) =>
        tool.Metadata.OfType<McpToolOwnerAttribute>().LastOrDefault() is { } owner
            ? ReferenceOrganization.PlaceOwner(owner.Module, "Shared supporting tools")
            : new("hosts", "Host interfaces", false, "DERP.Host");

    public static string FormatSchema(JsonElement schema) => JsonSerializer.Serialize(schema, SchemaFormatting);
}
