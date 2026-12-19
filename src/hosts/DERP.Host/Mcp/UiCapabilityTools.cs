using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DERP.Web.Mcp;

[McpServerToolType, McpToolOwner("DERP.UserInterfaceManagement")]
public sealed class UiCapabilityTools(UiCapabilityQueries queries, ScreenAddressResolver resolver)
{
    [McpServerTool(Name = "list_ui_capabilities", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Inspect code-owned UI screens, widgets, fields, actions, contexts, templates, regions and composition contracts. Requires ReadScreenLayouts. Definitions are not execution permissions; resource-dependent availability is NeedsContext. No business values or writes.")]
    public Task<UiCapabilitySnapshot> List(string? search = null, string? kind = null, string? module = null, string? context = null,
        UiAdoption? adoption = null, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Run(() => queries.ListAsync(new(search, kind, module, context, adoption, limit, offset), ct));

    [McpServerTool(Name = "get_ui_capability", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Inspect one UI definition using its kind and exact key from list_ui_capabilities, including schemas and relationships. Field/action keys are owner-qualified. Metadata only; does not execute actions or render widgets.")]
    public Task<UiCapabilitySummary> Get(string kind, string key, CancellationToken ct = default) => Run(() => queries.GetAsync(kind, key, ct));

    [McpServerTool(Name = "resolve_ui_address", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Resolve a semantic screen address and optional tab to an authorized canonical local URL. Context accepts declared identifiers only, never serialized entities. Returns capability IDs, not business data. This does not navigate a browser, save settings or execute business actions.")]
    public Task<ScreenAddressResult> Resolve(ScreenAddress address, CancellationToken ct = default) => Run(() => resolver.ResolveAsync(address, ct));

    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (UnauthorizedAccessException) { throw new McpException("UI capability access denied."); }
        catch (KeyNotFoundException) { throw new McpException("UI capability or resource was not found."); }
        catch (ArgumentException ex) { throw new McpException(ex.Message); }
    }
}
