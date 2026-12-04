using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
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
    private readonly PactlDeviceCatalog? _devices;
    private readonly AudioEngine? _audio;
    private readonly FfmpegLocator? _ffmpeg;
    private readonly RecordingSession? _recording;
    private readonly RecorderController? _controller;
    private readonly LinuxStartupGate _gate;
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.MeterIntervalMs) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.StatusIntervalMs) };
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        _gate = new LinuxStartupGate(new SessionCheckResult(SessionKind.X11, null), null, true);
    }

    public MainWindow(SessionCheckResult session) : this()
    {
        TitleText.IsVisible = session.Kind != SessionKind.Wayland;
        SavePathText.Text = AppPaths.OutputFolder;
        SavePathText.SetValue(ToolTip.TipProperty, AppPaths.OutputFolder);

        _launcher = LinuxChildProcessLauncher.Create();
        _devices = new PactlDeviceCatalog();
        var platform = new PlatformServices(
            new PulseSimpleCaptureFactory(_devices),
            _devices,
            _launcher,
            new UnixSocketPipeFactory(),
            new X11Grab(Environment.GetEnvironmentVariable(SessionCheck.DisplayVariable) ?? string.Empty),
            LinuxFfmpeg.LocatorOptions);
        _audio = new AudioEngine(platform.AudioCaptures);
        _ffmpeg = new FfmpegLocator(platform.Ffmpeg);
        _recording = new RecordingSession(_audio, platform, _ffmpeg);
        var firstRun = !File.Exists(AppPaths.SettingsFile);
        var settings = Settings.Load();
        string? capabilityError = null;
        try
        {
            _controller = new RecorderController(
                _recording,
                _audio,
                _devices,
                new AvaloniaScreenCatalog(Screens),
                _ffmpeg,
                settings,
                firstRun,
                settings.Save,
                action => Dispatcher.UIThread.Post(action));
            var ffmpegPath = _ffmpeg.Resolve();
            if (ffmpegPath is not null)
            {
                try
                {
                    capabilityError = LinuxFfmpeg.CheckCapabilities(ffmpegPath, _launcher);
                }
                catch (Exception error)
                {
                    capabilityError = "ERROR: " + error.Message;
                }
            }
        }
        catch (Exception error)
        {
            capabilityError = "ERROR: " + error.Message;
        }

        _gate = new LinuxStartupGate(session, capabilityError, _launcher.UsesParentDeathSignal);
        if (_controller is not null)
        {
            _controller.Changed += Render;
            SourceCycler.Changed += () => _controller.SelectSource(SourceCycler.Index);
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

    private async void RecButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_controller is null || !_gate.CanStart(_controller.Controls.RecEnabled)) return;
        await _controller.StartAsync();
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

    private void OpenButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            OutputFolderOpener.Open(AppPaths.OutputFolder);
        }
        catch (Exception error)
        {
            _controller?.ReportError(error.Message);
            if (_controller is null)
            {
                StatusText.Text = "ERROR: " + error.Message;
                StatusText.Foreground = (IBrush)Avalonia.Application.Current!.Resources["RedBrush"]!;
            }
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing) return;
        e.Cancel = true;
        var close = _controller is null || await _controller.PrepareCloseAsync();
        if (close)
        {
            _closing = true;
            Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _meterTimer.Stop();
        _statusTimer.Stop();
        _controller?.Dispose();
        _recording?.Dispose();
        _audio?.Dispose();
    }

    private void Render()
    {
        SetprivStatusText.Text = _gate.SetprivWarning;
        SetprivStatusText.IsVisible = _gate.SetprivWarning is not null;
        if (_controller is null)
        {
            DisableControls();
            SetStatus(new StatusLine(_gate.StatusOverride ?? "ERROR: startup failed", _gate.OverrideSeverity));
            return;
        }

        SourceCycler.SetItems(_controller.SourceLabels, _controller.SourceIndex);
        VideoQualityCycler.SetItems(_controller.VideoQualityLabels, _controller.VideoQualityIndex);
        AudioQualityCycler.SetItems(_controller.AudioQualityLabels, _controller.AudioQualityIndex);
        MicCycler.SetItems(_controller.MicNames, _controller.MicIndex);
        SpeakerCycler.SetItems(_controller.SpeakerNames, _controller.SpeakerIndex);
        var controls = _controller.Controls;
        SourceCycler.IsEnabled = controls.SourceEnabled;
        VideoQualityCycler.IsEnabled = controls.VideoQualityEnabled;
        AudioQualityCycler.IsEnabled = controls.AudioQualityEnabled;
        MicCycler.IsEnabled = controls.MicEnabled;
        SpeakerCycler.IsEnabled = controls.SpeakerEnabled;
        RecButton.IsEnabled = _gate.CanStart(controls.RecEnabled);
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
    }

    private void DisableControls()
    {
        SourceCycler.IsEnabled = false;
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
