namespace DERP.DatabaseAdministration;

/// <summary>Unexpected diagnostic provider failure with no SQL or provider details attached.</summary>
public sealed class DatabaseReadException() : Exception("The database read could not be completed.");
