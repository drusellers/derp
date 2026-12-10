using DERP.Abstractions;

namespace DERP.Web.Development;

/// <summary>Legacy explicit test adapter, not registered by the runtime. Browser requests use IAM-verified RequestIdentity.</summary>
public sealed class DevWebActor : ICurrentActor
{
    public string ActorId => "web-dev";
}
