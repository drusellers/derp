using System.Runtime.CompilerServices;

// Existing trusted transaction coordinators may implement their own document correction commands.
// This does not expose a manual/API override for source-owned journals.
[assembly: InternalsVisibleTo("DERP.SalesOperations")]
[assembly: InternalsVisibleTo("DERP.PurchasingOperations")]
