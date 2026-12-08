using System.Diagnostics;

namespace DERP.UserInterfaceManagement;

public static class UiDiagnostics
{
    public static readonly ActivitySource Source = new("DERP.UI");
    public static Activity? Start(string name, string? screenKey = null) =>
        Source.StartActivity(name)?.SetTag("screen.key", screenKey);

    public static Activity? StartWidget(string name, string screenKey, string widgetKey, string regionKey) =>
        Start(name, screenKey)?.SetTag("widget.key", widgetKey)?.SetTag("region.key", regionKey);

    public static void Failed(Activity? activity, Exception exception)
    {
        activity?.SetStatus(ActivityStatusCode.Error);
        activity?.SetTag("error.code", exception is OperationCanceledException ? "cancelled" : "failed");
    }
}
