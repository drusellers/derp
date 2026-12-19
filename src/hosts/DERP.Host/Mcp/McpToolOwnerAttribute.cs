namespace DERP.Web.Mcp;

/// <summary>Declares the owning module for reference grouping, not tool authorization.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class McpToolOwnerAttribute(string module) : Attribute
{
    public string Module { get; } = module;
}
