namespace DERP.Web.UserInterfaceManagement;

/// <summary>Stable logical screen identity, independent of its route and implementation.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ScreenAttribute(string key) : Attribute
{
    public string Key { get; } = key;
}
