using DERP.EventManagement;

namespace DERP.Web.Widgets.Events;

public static class EventFailureLabels
{
    public static string Describe(EventFailureCategory? category) => category switch
    {
        EventFailureCategory.Authorization => "Permission denied",
        EventFailureCategory.Contract => "Event contract failure",
        EventFailureCategory.LeaseExpired => "Worker lease expired",
        EventFailureCategory.Cancelled => "Attempt cancelled",
        EventFailureCategory.HandlerFailure => "Handler failure",
        _ => "No failure recorded"
    };
}
