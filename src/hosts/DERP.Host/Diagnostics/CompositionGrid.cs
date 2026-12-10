namespace DERP.Web.Diagnostics;

/// <summary>Request-only local tooling flag. It neither changes composition nor authorizes business data.</summary>
public sealed record CompositionGrid(string ScreenKey);
