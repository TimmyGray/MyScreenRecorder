using MyScreenRecorder.Controller;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxStartupGateTests
{
    [Fact]
    public void Capable_X11_with_parent_death_signal_allows_only_a_controller_enabled_start()
    {
        var gate = Gate();

        Assert.True(gate.CanStart(true));
        Assert.False(gate.CanStart(false));
        Assert.Null(gate.StatusOverride);
        Assert.Null(gate.SetprivWarning);
        Assert.Null(gate.RecoveryWarning);
    }

    [Fact]
    public void Wayland_disables_rec_and_has_the_exact_error_status()
    {
        var gate = Gate(SessionKind.Wayland);

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: Wayland session is not supported. Log in with an Xorg (X11) session.", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void No_display_disables_rec_even_though_the_process_normally_exits_before_composition()
    {
        var gate = Gate(SessionKind.NoDisplay);

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: DISPLAY is not set. MyScreenRecorder needs an Xorg (X11) session.", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void Capability_error_disables_rec_and_is_not_reworded()
    {
        var gate = Gate(capabilityError: "ERROR: ffmpeg at /opt/ffmpeg lacks x11grab/unix support");

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: ffmpeg at /opt/ffmpeg lacks x11grab/unix support", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
    }

    [Fact]
    public void Capability_query_failure_is_an_error_not_an_unsupported_claim()
    {
        var gate = Gate(capabilityError: "ERROR: ffmpeg -hide_banner -devices exited with code 7");

        Assert.False(gate.CanStart(true));
        Assert.Equal("ERROR: ffmpeg -hide_banner -devices exited with code 7", gate.StatusOverride);
        Assert.DoesNotContain("lacks x11grab/unix support", gate.StatusOverride);
    }

    [Fact]
    public void Missing_parent_death_signal_disables_rec_and_shows_only_the_separate_warning()
    {
        var gate = Gate(parentDeathSignal: false);

        Assert.False(gate.CanStart(true));
        Assert.Null(gate.StatusOverride);
        Assert.Equal("WARNING: setpriv not found; ffmpeg may outlive a crash", gate.SetprivWarning);
    }

    [Fact]
    public void Wayland_status_wins_over_capability_error_and_setpriv_warning_stays_visible()
    {
        var gate = Gate(SessionKind.Wayland, "ERROR: capability", parentDeathSignal: false);

        Assert.Equal(SessionCheck.WaylandMessage, gate.StatusOverride);
        Assert.Equal(LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.False(gate.CanStart(true));
    }

    [Fact]
    public void Capability_error_and_setpriv_warning_are_independent_on_X11()
    {
        var gate = Gate(capabilityError: "ERROR: capability", parentDeathSignal: false);

        Assert.Equal("ERROR: capability", gate.StatusOverride);
        Assert.Equal(LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.False(gate.CanStart(true));
    }

    [Fact]
    public void Preview_gate_requires_X11_capability_and_parent_death_signal_without_controller_state()
    {
        Assert.True(Gate().CanPreview);
        Assert.False(Gate(SessionKind.Wayland).CanPreview);
        Assert.False(Gate(SessionKind.NoDisplay).CanPreview);
        Assert.False(Gate(capabilityError: "ERROR: capability").CanPreview);
        Assert.False(Gate(parentDeathSignal: false).CanPreview);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "ERROR: capability")]
    public void Confirmed_survivor_blocks_capture_and_overrides_capability_diagnostics(bool wrapped, string? error)
    {
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), error, wrapped, OrphanSweepResult.Blocked);

        Assert.Equal("ERROR: Previous recording may still be active. Restart MyScreenRecorder.", gate.StatusOverride);
        Assert.Equal(StatusSeverity.Error, gate.OverrideSeverity);
        Assert.Null(gate.RecoveryWarning);
        Assert.Equal(wrapped ? null : LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.False(gate.CanPreview);
        Assert.False(gate.AllowsScreenTools);
        Assert.False(gate.CanStart(true));
        Assert.False(MainWindow.CanStartRecording(gate, true, true));
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, null, false)]
    [InlineData(true, "ERROR: capability", false)]
    public void Incomplete_inspection_preserves_ordinary_eligibility_and_other_diagnostics(bool wrapped, string? error, bool eligible)
    {
        var gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), error, wrapped, OrphanSweepResult.Incomplete);

        Assert.Equal("WARNING: Could not check for a previous recording.", gate.RecoveryWarning);
        Assert.Equal(error, gate.StatusOverride);
        Assert.Equal(wrapped ? null : LinuxChildProcessLauncher.SetprivMissingWarning, gate.SetprivWarning);
        Assert.True(gate.AllowsScreenTools);
        Assert.Equal(eligible, gate.CanPreview);
        Assert.Equal(eligible, MainWindow.CanStartRecording(gate, true, true));
        Assert.False(MainWindow.CanStartRecording(gate, true, false));
    }

    private static LinuxStartupGate Gate(SessionKind kind = SessionKind.X11, string? capabilityError = null, bool parentDeathSignal = true)
    {
        return new LinuxStartupGate(new SessionCheckResult(kind, kind == SessionKind.Wayland ? SessionCheck.WaylandMessage : null), capabilityError, parentDeathSignal);
    }
}
