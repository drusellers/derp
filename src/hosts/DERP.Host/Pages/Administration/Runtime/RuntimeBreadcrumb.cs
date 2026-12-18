namespace DERP.Web.Pages.Administration.Runtime;

public sealed record RuntimeBreadcrumb(string? Current = null, string? ParentPage = null,
    string? ParentLabel = null, string? ParentPermission = null);
