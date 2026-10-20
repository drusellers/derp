using DERP.Abstractions;

namespace DERP.Web.Development;

/// <summary>Fixed audit label for this local dev/test host. This is not authentication.</summary>
public sealed class DevWebActor : ICurrentActor
{
    public string ActorId => "web-dev";
}
