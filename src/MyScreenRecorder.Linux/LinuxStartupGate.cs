using MyScreenRecorder.Controller;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal sealed record LinuxStartupGate(SessionCheckResult Session, string? CapabilityError, bool UsesParentDeathSignal)
{
    internal string? StatusOverride => Session.Kind switch
    {
        SessionKind.Wayland => SessionCheck.WaylandMessage,
        SessionKind.NoDisplay => SessionCheck.NoDisplayMessage,
        _ => CapabilityError,
    };

    internal StatusSeverity OverrideSeverity => StatusOverride?.StartsWith("ERROR", System.StringComparison.Ordinal) == true
        ? StatusSeverity.Error
        : StatusSeverity.Warning;

    internal string? SetprivWarning => UsesParentDeathSignal ? null : LinuxChildProcessLauncher.SetprivMissingWarning;

    internal bool CanPreview => Session.Kind == SessionKind.X11 && CapabilityError is null && UsesParentDeathSignal;

    internal bool CanStart(bool controllerCanStart)
    {
        return controllerCanStart && CanPreview;
    }
}
