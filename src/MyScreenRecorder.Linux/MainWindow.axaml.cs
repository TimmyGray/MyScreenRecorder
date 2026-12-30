using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Controller;
using MyScreenRecorder.Platform;
using MyScreenRecorder.Platform.Linux;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder.Linux;

public partial class MainWindow : Window
{
    private readonly LinuxChildProcessLauncher? _launcher;
    private readonly PulseDeviceCatalog? _devices;
    private readonly AudioEngine? _audio;
    private readonly FfmpegLocator? _ffmpeg;
    private readonly RecordingSession? _recording;
    private readonly FfmpegPreview? _preview;
    private readonly RecorderController? _controller;
    private readonly LinuxStartupGate _gate;
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.MeterIntervalMs) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.StatusIntervalMs) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private WriteableBitmap? _previewBitmap;
    private bool _closing;
    private bool _closePending;
    private bool _opened;
    private readonly AvaloniaScreenCatalog? _screenCatalog;
    private readonly RegionSelectionGuard _regionSelection = new();
    private readonly string _display = string.Empty;
    private readonly LinuxOverlayManager? _overlays;
    private bool _overlayUnavailable;
    private bool _uiReady;
    private readonly PreviewStartTransition _previewStart = new();
    private readonly OpenOperation _openOperation;

    public MainWindow()
    {
        InitializeComponent();
        _openOperation = new OpenOperation(OutputFolderOpener.SelectAsync, OutputFolderOpener.Open, ReportOpenError, SyncOpenButton);
        _gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
        _uiReady = true;
    }

    public MainWindow(SessionCheckResult session) : this()
    {
        TitleText.IsVisible = session.Kind != SessionKind.Wayland;
        var outputRoot = AppPaths.OutputFolder;
        SavePathText.Text = outputRoot;
        SavePathText.SetValue(ToolTip.TipProperty, outputRoot);

        _display = Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) ?? string.Empty;
        _screenCatalog = new AvaloniaScreenCatalog(Screens);
        _launcher = LinuxChildProcessLauncher.Create();
        _devices = new PulseDeviceCatalog();
        var platform = new PlatformServices(
            new PulseSimpleCaptureFactory(_devices),
            _devices,
            _launcher,
            new UnixSocketPipeFactory(),
            new X11Grab(_display),
            LinuxFfmpeg.LocatorOptions);
        _audio = new AudioEngine(platform.AudioCaptures);
        _ffmpeg = new FfmpegLocator(platform.Ffmpeg);
        _recording = new RecordingSession(_audio, platform, _ffmpeg);
        var firstRun = !File.Exists(AppPaths.SettingsFile);
        var settings = Settings.Load();
        string? capabilityError = null;
        string? ffmpegPath = null;
        var recovery = OrphanSweepResult.Clear;
        try
        {
            ffmpegPath = _ffmpeg.Resolve();
            if (session.Kind == SessionKind.X11 && ffmpegPath is not null)
            {
                recovery = _launcher.RecoverSegments(ffmpegPath, outputRoot);
            }
            _controller = new RecorderController(
                _recording,
                _audio,
                _devices,
                _screenCatalog,
                _ffmpeg,
                settings,
                firstRun,
                settings.Save,
                action => Dispatcher.UIThread.Post(action));
            if (ffmpegPath is not null)
            {
                capabilityError = LinuxFfmpeg.CheckCapabilities(ffmpegPath, _launcher);
            }
        }
        catch (Exception error)
        {
            capabilityError = "ERROR: " + error.Message;
        }

        _gate = new LinuxStartupGate(session, capabilityError, _launcher.UsesParentDeathSignal, recovery);
        if (_controller is not null && ffmpegPath is not null && _gate.CanPreview)
        {
            _preview = new FfmpegPreview(_launcher, ffmpegPath, _display, action => Dispatcher.UIThread.Post(action), ShowPreviewFrame);
            _previewTimer.Tick += (_, _) => { if (!_previewStart.Pending) _preview.Tick(); };
        }

        if (_controller is not null && _gate.AllowsScreenTools)
        {
            try { _overlays = new LinuxOverlayManager(new LinuxOverlayRenderer(_display)); }
            catch { _overlayUnavailable = true; }
        }

        if (_controller is not null)
        {
            _controller.Changed += Render;
            SourceCycler.Changed += () => { if (!_previewStart.Pending && _regionSelection.AllowsCommands(_closePending || _closing)) _controller.SelectSource(SourceCycler.Index); };
            VideoQualityCycler.Changed += () => _controller.SelectVideoQuality(VideoQualityCycler.Index);
            AudioQualityCycler.Changed += () => _controller.SelectAudioQuality(AudioQualityCycler.Index);
            MicCycler.Changed += () => _controller.SelectMic(MicCycler.Index);
            SpeakerCycler.Changed += () => _controller.SelectSpeaker(SpeakerCycler.Index);
            _meterTimer.Tick += (_, _) => TickMeters();
            _statusTimer.Tick += (_, _) => _controller.UpdateStatus();
            _meterTimer.Start();
            _statusTimer.Start();
        }

        Render();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _opened = true;
        _previewTimer.Start();
        Render();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_uiReady && change.Property == WindowStateProperty)
        {
            if (WindowState == WindowState.Minimized) _previewStart.Invalidate();
            Render();
        }
    }

    private async void RecButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is null) return;
        var target = _controller.Target;
        try
        {
            await _previewStart.RunAsync(
                () => _opened && !_closePending && !_closing && WindowState != WindowState.Minimized &&
                    _regionSelection.Current is null && ReferenceEquals(target, _controller.Target) &&
                    CanStartRecording(_gate, _regionSelection.AllowsCommands(_closePending || _closing), _controller.Controls.RecEnabled),
                () => _overlays?.PrepareStart() ?? true,
                ClearPreviewForRecording, WaitForPreviewClearRenderedAsync, _controller.StartAsync, RefreshPreviewStart);
        }
        catch (Exception error)
        {
            if (!_closing && !_closePending) _controller.ReportError(error.Message);
        }
    }

    internal static bool CanStartRecording(LinuxStartupGate gate, bool commandsAllowed, bool controllerCanStart) =>
        commandsAllowed && gate.CanStart(controllerCanStart);

    private void RefreshPreviewStart()
    {
        if (_opened && !_closePending && !_closing) Render();
    }

    private bool ClearPreviewForRecording()
    {
        _preview?.Update(_controller?.Target, false);
        bool hadFrame = PreviewImage.Source is not null;
        PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        return hadFrame;
    }

    private async Task WaitForPreviewClearRenderedAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        var visual = ElementComposition.GetElementVisual(PreviewImage)
            ?? throw new InvalidOperationException("Could not confirm preview clearing.");
        var batch = visual.Compositor.RequestCompositionBatchCommitAsync();
        await Dispatcher.UIThread.AwaitWithPriority(batch.Rendered, DispatcherPriority.Normal);
    }

    private bool CanSelectRegion => _controller is not null && _screenCatalog is not null &&
        _gate.AllowsScreenTools && _controller.Controls.RegionEnabled &&
        _controller.Overlay == OverlayMode.Idle && !_previewStart.Pending && _regionSelection.AllowsCommands(_closePending || _closing);

    private async void RegionButton_Click(object? sender, RoutedEventArgs e)
    {
        if (!CanSelectRegion) return;
        var operation = new RegionSelector();
        if (!_regionSelection.TryBegin(operation)) return;
        try
        {
            Render();
            var result = await operation.SelectAsync(_screenCatalog!.Monitors, _screenCatalog.ScaleFor, _display);
            var eligible = !_closePending && !_closing && _controller is not null &&
                _controller.Controls.RegionEnabled && _controller.Overlay == OverlayMode.Idle && result is not null;
            _regionSelection.ApplyIfCurrent(operation, eligible, () => _controller!.SetRegion(result!.Bounds, result.MonitorNumber));
        }
        catch (Exception error)
        {
            if (_regionSelection.Owns(operation) && !_closePending && !_closing)
                _controller?.ReportError(error.Message);
        }
        finally
        {
            if (_regionSelection.Owns(operation))
            {
                _regionSelection.End(operation);
                if (!_closePending && !_closing) Render();
            }
        }
    }

    private async void PauseButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null) await _controller.PauseOrResumeAsync();
    }

    private async void StopButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null) await _controller.StopAsync();
    }

    private async void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is not null)
        {
            await _controller.CancelAsync(() => new ConfirmCancelWindow().ShowDialog<bool>(this));
        }
    }

    private async void OpenButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_closePending || _closing || _openOperation.Pending) return;
        try
        {
            var target = _controller?.LastFile;
            await _openOperation.RunAsync(target, AppPaths.OutputFolder);
        }
        catch (Exception error)
        {
            if (!_closePending && !_closing) ReportOpenError(error);
        }
    }

    private void SyncOpenButton() => OpenButton.IsEnabled = !_closePending && !_closing && !_openOperation.Pending;

    private void ReportOpenError(Exception error)
    {
        _controller?.ReportError(error.Message);
        if (_controller is null && _gate.Recovery != OrphanSweepResult.Blocked)
        {
            StatusText.Text = "ERROR: " + error.Message;
            StatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources["RedBrush"]!;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing) return;
        e.Cancel = true;
        if (_closePending) return;
        _closePending = true;
        _openOperation.Invalidate();
        _previewStart.Invalidate();
        var selection = _regionSelection.Invalidate();
        selection?.Cancel();
        Render();
        var close = _controller is null || await _controller.PrepareCloseAsync();
        if (close)
        {
            _closing = true;
            Close();
        }
        else
        {
            _closePending = false;
            Render();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _opened = false;
        _closePending = true;
        _openOperation.Invalidate();
        _previewStart.Invalidate();
        var selection = _regionSelection.Invalidate();
        selection?.Cancel();
        _meterTimer.Stop();
        _statusTimer.Stop();
        _previewTimer.Stop();
        _overlays?.Dispose();
        _preview?.Dispose();
        PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _controller?.Dispose();
        _recording?.Dispose();
        _audio?.Dispose();
    }

    private void Render()
    {
        if (_controller is not null && _recording is not null && _screenCatalog is not null)
            _overlays?.Update(_opened && !_closePending && !_closing && !_previewStart.Pending && _regionSelection.Current is null && WindowState != WindowState.Minimized,
                _recording.State, _controller.Overlay, _controller.Target, _screenCatalog.Monitors);
        SyncOpenButton();
        var overlayUnsafe = _overlays?.Unsafe == true;
        OverlayStatusText.Text = overlayUnsafe ? "ERROR: Could not hide X11 overlays" : "WARNING: X11 overlays unavailable";
        OverlayStatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources[overlayUnsafe ? "RedBrush" : "YellowBrush"]!;
        OverlayStatusText.IsVisible = overlayUnsafe || _overlayUnavailable || _overlays?.Unavailable == true;
        SetprivStatusText.Text = _gate.SetprivWarning;
        SetprivStatusText.IsVisible = _gate.SetprivWarning is not null;
        RecoveryStatusText.Text = _gate.RecoveryWarning;
        RecoveryStatusText.IsVisible = _gate.RecoveryWarning is not null;
        if (_controller is null)
        {
            DisableControls();
            SetStatus(new StatusLine(_gate.StatusOverride ?? "ERROR: startup failed", _gate.OverrideSeverity));
            SyncPreview();
            return;
        }

        SourceCycler.SetItems(_controller.SourceLabels, _controller.SourceIndex);
        VideoQualityCycler.SetItems(_controller.VideoQualityLabels, _controller.VideoQualityIndex);
        AudioQualityCycler.SetItems(_controller.AudioQualityLabels, _controller.AudioQualityIndex);
        MicCycler.SetItems(_controller.MicNames, _controller.MicIndex);
        SpeakerCycler.SetItems(_controller.SpeakerNames, _controller.SpeakerIndex);
        var controls = _controller.Controls;
        SourceCycler.IsEnabled = controls.SourceEnabled && !_previewStart.Pending && _regionSelection.AllowsCommands(_closePending || _closing);
        RegionButton.IsEnabled = CanSelectRegion;
        VideoQualityCycler.IsEnabled = controls.VideoQualityEnabled;
        AudioQualityCycler.IsEnabled = controls.AudioQualityEnabled;
        MicCycler.IsEnabled = controls.MicEnabled;
        SpeakerCycler.IsEnabled = controls.SpeakerEnabled;
        RecButton.IsEnabled = !_previewStart.Pending && _regionSelection.AllowsCommands(_closePending || _closing) && _gate.CanStart(controls.RecEnabled) && !overlayUnsafe;
        PauseButton.IsEnabled = controls.PauseEnabled;
        PauseButton.Content = controls.PauseLabel;
        StopButton.IsEnabled = controls.StopEnabled;
        CancelButton.IsEnabled = controls.CancelEnabled;

        var status = _gate.StatusOverride is { } text && _recording!.State == RecordingState.Idle
            ? new StatusLine(text, _gate.OverrideSeverity)
            : _controller.Status;
        SetStatus(status);
        var audioError = LinuxAudioStatus.Text(_devices!.LastError, _audio!.LastError);
        AudioStatusText.Text = audioError;
        AudioStatusText.IsVisible = audioError is not null;
        SyncPreview();
    }

    private void SyncPreview()
    {
        _preview?.Update(
            _controller?.Target,
            _opened && !_closePending && !_previewStart.Pending && WindowState != WindowState.Minimized && _gate.CanPreview);
    }

    private void ShowPreviewFrame(PreviewSpec spec, byte[] bytes)
    {
        if (_previewStart.Pending || !_opened || _closePending || _closing) return;
        if (_previewBitmap is null || _previewBitmap.PixelSize.Width != spec.Width || _previewBitmap.PixelSize.Height != spec.Height)
        {
            PreviewImage.Source = null;
            _previewBitmap?.Dispose();
            _previewBitmap = new WriteableBitmap(
                new PixelSize(spec.Width, spec.Height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            PreviewImage.Source = _previewBitmap;
        }

        using (var locked = _previewBitmap.Lock())
        {
            var rowBytes = spec.Width * 4;
            for (var y = 0; y < spec.Height; y++)
            {
                Marshal.Copy(bytes, y * rowBytes, IntPtr.Add(locked.Address, y * locked.RowBytes), rowBytes);
            }
        }
        PreviewImage.InvalidateVisual();
    }

    private void DisableControls()
    {
        SourceCycler.IsEnabled = false;
        RegionButton.IsEnabled = false;
        VideoQualityCycler.IsEnabled = false;
        AudioQualityCycler.IsEnabled = false;
        MicCycler.IsEnabled = false;
        SpeakerCycler.IsEnabled = false;
        RecButton.IsEnabled = false;
        PauseButton.IsEnabled = false;
        StopButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        AudioStatusText.IsVisible = false;
    }

    private void SetStatus(StatusLine status)
    {
        StatusText.Text = status.Text;
        StatusText.SetValue(ToolTip.TipProperty, status.Text);
        var brush = status.Severity switch
        {
            StatusSeverity.Recording or StatusSeverity.Error => "RedBrush",
            StatusSeverity.Warning => "YellowBrush",
            StatusSeverity.Success => "GreenBrush",
            _ => "FgBrush",
        };
        StatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources[brush]!;
    }

    private void TickMeters()
    {
        _controller!.TickMeters();
        MicMeter.SetLevel(_controller.MicLevel);
        SpeakerMeter.SetLevel(_controller.SpeakerLevel);
    }
}
