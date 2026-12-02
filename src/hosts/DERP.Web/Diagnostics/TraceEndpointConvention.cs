using DERP.Web.Api;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace DERP.Web.Diagnostics;

// API Explorer uses action metadata, so declare platform ownership before descriptors are built.
public sealed class TraceEndpointConvention : IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        if (action.Controller.ControllerType.AsType() != typeof(TraceController)) return;
        foreach (var selector in action.Selectors)
            selector.EndpointMetadata.Add(new ResourcePlatformEndpointMetadata("Ephemeral trusted-local diagnostics, not a business resource."));
    }
}
