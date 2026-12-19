using System.ComponentModel;
using DERP.Abstractions.Modules;
using DERP.ModuleManagement;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DERP.Web.Mcp;

[McpServerToolType, McpToolOwner("DERP.ModuleManagement")]
public sealed class ModuleTools(ModuleQueries queries)
{
    [McpOperation("modules.list")]
    [McpServerTool(Name = "list_modules", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Inspect owner-contributed C# module definitions. Requires modules.catalog.read. Registration grants no execution permission; publicSurfaceReviewed=false means operation migration is incomplete.")]
    public Task<ModulePage> List(string? category = null, string? subsystem = null, string? search = null,
        int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Run(() => queries.ListModules(new(category, subsystem, search, limit, offset), ct));

    [McpOperation("modules.surface")]
    [McpServerTool(Name = "get_module", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Inspect one module and its registered host adapter surface. Use the qualified module key or assembly alias returned by list_modules. Metadata only; never dispatches a command.")]
    public Task<ModuleSurfaceSnapshot> Get(string key, CancellationToken ct = default) =>
        Run(() => queries.GetModuleSurface(key, ct));

    [McpOperation("modules.schemas")]
    [McpServerTool(Name = "get_module_operation_schemas", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Inspect registered module operation request/result JSON Schemas. Arbitrary CLR types cannot be selected. Schema shape is not domain validation or execution permission.")]
    public Task<ModuleOperationSchemas> Schemas(string key, string operationId, CancellationToken ct = default) =>
        Run(() => queries.GetOperationSchemas(new(key, operationId), ct));

    [McpOperation(DERP.ModuleDeclarations.ModuleManagementModule.CapabilityReferenceOperationId)]
    [McpServerTool(Name = "list_business_capabilities", ReadOnly = true, OpenWorld = false, UseStructuredContent = true),
     Description("Export code-owned business capabilities and explicit operation, permission and event relationships. Optionally filter by module. Does not verify runtime readiness or grant execution.")]
    public Task<CapabilityReference> Capabilities(string? module = null, CancellationToken ct = default) =>
        Run(() => queries.GetCapabilityReference(new(module), ct));

    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (UnauthorizedAccessException) { throw new McpException("Module inspection denied."); }
        catch (KeyNotFoundException) { throw new McpException("Module not found."); }
        catch (ArgumentException ex) { throw new McpException(ex.Message); }
    }
}
