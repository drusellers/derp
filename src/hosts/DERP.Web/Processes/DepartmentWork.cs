using DERP.Abstractions;

namespace DERP.Web.Processes;

/// <summary>Queue entries, not distinct documents or a prediction that commands will succeed.</summary>
public sealed record DepartmentWork(ErpRole Role, IReadOnlyList<WorkSection> Sections)
{
    public bool Unavailable => Sections.Any(s => s.Unavailable || s.Count is null);
    public long Count => Sections.Sum(s => s.Count ?? 0);
    public string State => Unavailable ? "unavailable" : Count > 0 ? "active" : "quiet";
    public string Label => Unavailable ? "Work unavailable" : Count > 0 ? "Work to do" : "No queued work";
}
