using DERP.Abstractions.Modules;
using ModelContextProtocol.Server;

namespace DERP.Web.Mcp;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class McpOperationAttribute(string operationId) : Attribute
{
    public string OperationId { get; } = operationId;
    public string? CoverageLimit { get; set; }
}

/// <summary>Inspects tool registrations in the MCP server, not tool classes, and never invokes a tool.</summary>
internal sealed class ModuleMcpSurfaceProvider(IEnumerable<McpServerTool> tools, IWebHostEnvironment environment) : IModuleSurfaceProvider
{
    public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!environment.IsDevelopment()) return Task.FromResult(new ModuleSurfaceSet([], ["mcp:development-only"]));
        var rows = new List<ModuleSurfaceContribution>();
        foreach (var tool in tools)
        {
            var owner = tool.Metadata.OfType<McpToolOwnerAttribute>().LastOrDefault()?.Module;
            var binding = tool.Metadata.OfType<McpOperationAttribute>().SingleOrDefault();
            if (owner != module.AssemblyName || binding is null) continue;
            var operation = module.Operations.SingleOrDefault(o => o.Id == binding.OperationId)
                ?? throw new InvalidOperationException("MCP tool references an undeclared module operation.");
            var descriptor = tool.ProtocolTool;
            rows.Add(new(owner, "operation", "mcp:" + descriptor.Name, operation.Name, "mcp", descriptor.Name, true,
                operation.Permissions, operation.Id)
            {
                Origin = "transport", BindingVerified = true, CoverageLimit = binding.CoverageLimit,
                Effect = descriptor.Annotations?.ReadOnlyHint == true ? "read" : "unknown"
            });
        }
        return Task.FromResult(new ModuleSurfaceSet(rows.AsReadOnly(), []) { AssessedInterfaces = [ModuleInterface.Mcp] });
    }
}
