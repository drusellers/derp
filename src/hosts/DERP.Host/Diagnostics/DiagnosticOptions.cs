namespace DERP.Web.Diagnostics;

public sealed class DiagnosticOptions
{
    public bool Enabled { get; set; }
    public TimeSpan Retention { get; set; } = TimeSpan.FromMinutes(5);
    public int MaximumTraces { get; set; } = 500;
    public int MaximumSpans { get; set; } = 500;
}
