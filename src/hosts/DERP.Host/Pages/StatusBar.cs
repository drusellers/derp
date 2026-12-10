namespace DERP.Web.Pages;

/// <summary>Read-only document facts, not workflow authorization or live announcements.</summary>
public sealed record StatusBar(string Label, params StatusBarItem[] Items);

public sealed record StatusBarItem(string Label, string Value, bool Badge = false, string? Detail = null, string? Href = null);
