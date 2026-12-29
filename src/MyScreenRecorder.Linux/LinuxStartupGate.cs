using MyScreenRecorder.Controller;
using MyScreenRecorder.Platform.Linux;

namespace MyScreenRecorder.Linux;

internal sealed record LinuxStartupGate(SessionCheckResult Session, string? CapabilityError, bool UsesParentDeathSignal,
    OrphanSweepResult Recovery = OrphanSweepResult.Clear)
{
    internal string? StatusOverride => Session.Kind switch
    {
        SessionKind.Wayland => SessionCheck.WaylandMessage,
        SessionKind.NoDisplay => SessionCheck.NoDisplayMessage,
        _ when Recovery == OrphanSweepResult.Blocked => "ERROR: Previous recording may still be active. Restart MyScreenRecorder.",
        _ => CapabilityError,
    };

    internal StatusSeverity OverrideSeverity => StatusOverride?.StartsWith("ERROR", System.StringComparison.Ordinal) == true
        ? StatusSeverity.Error
        : StatusSeverity.Warning;

    internal string? SetprivWarning => UsesParentDeathSignal ? null : LinuxChildProcessLauncher.SetprivMissingWarning;

    internal string? RecoveryWarning => Recovery == OrphanSweepResult.Incomplete
        ? "WARNING: Could not check for a previous recording."
        : null;

    internal bool AllowsScreenTools => Session.Kind == SessionKind.X11 && Recovery != OrphanSweepResult.Blocked;

    internal bool CanPreview => AllowsScreenTools && CapabilityError is null && UsesParentDeathSignal;

    internal bool CanStart(bool controllerCanStart)
    {
        return controllerCanStart && CanPreview;
    }
}
