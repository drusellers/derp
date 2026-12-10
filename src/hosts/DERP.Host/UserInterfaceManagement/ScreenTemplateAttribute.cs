using DERP.Web.TagHelpers;

namespace DERP.Web.UserInterfaceManagement;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class ScreenTemplateAttribute(EntityScreenTemplate template) : Attribute
{
    public EntityScreenTemplate Template { get; } = template;
}

