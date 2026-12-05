namespace DERP.GL;

/// <summary>Explicit request to create a posting account; the owning role determines its type.</summary>
public sealed record AccountCreation(string Number, string Name);
