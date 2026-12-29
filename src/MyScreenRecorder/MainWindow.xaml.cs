using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Controller;
using MyScreenRecorder.Overlay;
using MyScreenRecorder.Platform;
using MyScreenRecorder.Platform.Windows;
using MyScreenRecorder.Recording;

namespace MyScreenRecorder;

public partial class MainWindow : Window
{
    private readonly Settings _settings;
    private readonly bool _firstRun;
    private readonly PlatformServices _platform = new(
        new WasapiAudioCaptureFactory(),
        new MmDeviceCatalog(),
        new JobObjectProcessLauncher(),
        new WindowsNamedPipeFactory(),
        new GdiGrab(),
        new FfmpegLocatorOptions("ffmpeg.exe", typeof(MainWindow).Assembly, "ffmpeg.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyScreenRecorder")));
    private readonly FfmpegLocator _ffmpeg;
    private readonly AudioEngine _audio;
    private readonly RecordingSession _session;
    private readonly OverlayManager _overlay = new();
    private readonly PreviewGrabber _preview;
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.MeterIntervalMs) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromMilliseconds(RecorderController.StatusIntervalMs) };
    private RecorderController? _controller;
    private bool _pickerPending;
    private bool _closePending;
    private bool _closeApproved;
    private bool _closed;

    public MainWindow()
    {
        _audio = new AudioEngine(_platform.AudioCaptures);
        _ffmpeg = new FfmpegLocator(_platform.Ffmpeg);
        InitializeComponent();
        _firstRun = !File.Exists(AppPaths.SettingsFile);
        _settings = Settings.Load();
        _session = new RecordingSession(_audio, _platform, _ffmpeg);
        _preview = new PreviewGrabber(frame => { if (!_closed) PreviewImage.Source = frame; });
        RecButton.IsEnabled = false;
        RegionButton.IsEnabled = false;
        _meterTimer.Tick += (_, _) => TickMeters();
        _statsTimer.Tick += (_, _) => ActiveController?.UpdateStatus();
        Tips.ForTrimmed(StatusText);
        Tips.ForTrimmed(SavePathText);
        Tips.Set(SavePathText, AppPaths.OutputFolder);
        Loaded += (_, _) => Initialize();
    }

    private void Initialize()
    {
        if (_closed || _controller != null) return;
        _controller = new RecorderController(_session, _audio, _platform.AudioDevices, new WindowsScreenCatalog(),
            _ffmpeg, _settings, _firstRun, _settings.Save, action => Dispatcher.BeginInvoke(action));
        _controller.Changed += Render;
        SourceCycler.Changed += () => ActiveController?.SelectSource(SourceCycler.Index);
        VideoQualityCycler.Changed += () => ActiveController?.SelectVideoQuality(VideoQualityCycler.Index);
        MicCycler.Changed += () => ActiveController?.SelectMic(MicCycler.Index);
        SpeakerCycler.Changed += () => ActiveController?.SelectSpeaker(SpeakerCycler.Index);
        AudioQualityCycler.Changed += () => ActiveController?.SelectAudioQuality(AudioQualityCycler.Index);
        UpdateLayout();
        Rect work = SystemParameters.WorkArea;
        Top = Math.Max(work.Top, Math.Min(Top, work.Bottom - ActualHeight));
        Render();
        _preview.Start();
        _meterTimer.Start();
        _statsTimer.Start();
    }

    private RecorderController? ActiveController => _closed || _closePending ? null : _controller;

    private void Render()
    {
        if (_closed || _controller == null) return;
        var c = _controller;
        SourceCycler.SetItems(c.SourceLabels, c.SourceIndex);
        VideoQualityCycler.SetItems(c.VideoQualityLabels, c.VideoQualityIndex);
        MicCycler.SetItems(c.MicNames, c.MicIndex);
        SpeakerCycler.SetItems(c.SpeakerNames, c.SpeakerIndex);
        AudioQualityCycler.SetItems(c.AudioQualityLabels, c.AudioQualityIndex);
        var controls = c.Controls;
        SourceCycler.IsEnabled = controls.SourceEnabled;
        VideoQualityCycler.IsEnabled = controls.VideoQualityEnabled;
        MicCycler.IsEnabled = controls.MicEnabled;
        SpeakerCycler.IsEnabled = controls.SpeakerEnabled;
        AudioQualityCycler.IsEnabled = controls.AudioQualityEnabled;
        RegionButton.IsEnabled = controls.RegionEnabled && !_pickerPending && !_closePending;
        RecButton.IsEnabled = controls.RecEnabled;
        PauseButton.IsEnabled = controls.PauseEnabled;
        PauseButton.Content = controls.PauseLabel;
        StopButton.IsEnabled = controls.StopEnabled;
        CancelButton.IsEnabled = controls.CancelEnabled;
        Tips.Set(StatusText, c.Status.Text);
        string brush = c.Status.Severity switch
        {
            StatusSeverity.Recording or StatusSeverity.Error => "RedBrush",
            StatusSeverity.Warning => "YellowBrush",
            StatusSeverity.Success => "GreenBrush",
            _ => "FgBrush"
        };
        StatusText.Foreground = (Brush)FindResource(brush);
        _preview.Target = c.Target;
        _overlay.Update(c.Target, c.Overlay switch
        {
            OverlayMode.Recording => OverlayState.Recording,
            OverlayMode.Paused => OverlayState.Paused,
            _ => OverlayState.Idle
        });
    }

    private void TickMeters()
    {
        RecorderController? controller = ActiveController;
        if (controller == null) return;
        controller.TickMeters();
        MicMeter.SetLevel(controller.MicLevel);
        SpeakerMeter.SetLevel(controller.SpeakerLevel);
    }

    private async void RegionButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (_pickerPending || controller == null) return;
        _pickerPending = true;
        try
        {
            RegionButton.IsEnabled = false;
            RegionResult? result = await RegionSelector.SelectAsync();
            if (!_closed && !_closePending && result != null) controller.SetRegion(result.Bounds, result.MonitorNumber);
        }
        finally
        {
            _pickerPending = false;
            if (!_closed && !_closePending) Render();
        }
    }

    private async void RecButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (controller != null) await controller.StartAsync();
    }

    private async void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (controller != null) await controller.PauseOrResumeAsync();
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (controller != null) await controller.StopAsync();
    }

    private async void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (controller == null) return;
        await controller.CancelAsync(() => Task.FromResult(MessageBox.Show(
            this,
            "Discard this recording? It will not be saved.",
            "CANCEL RECORDING",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes));
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        RecorderController? controller = ActiveController;
        if (controller == null) return;
        try
        {
            string? lastFile = controller.LastFile;
            if (lastFile != null) Process.Start("explorer.exe", $"/select,\"{lastFile}\"");
            else Process.Start("explorer.exe", $"\"{AppPaths.OutputFolder}\"");
        }
        catch (Exception ex) { controller.ReportError(ex.Message); }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (!_closed) _overlay.SetVisible(WindowState != WindowState.Minimized);
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _closed || _closeApproved) return;
        if (_closePending) { e.Cancel = true; return; }
        if (_controller == null) return;

        _closePending = true;
        try
        {
            e.Cancel = true;
            Task<bool> decision = _controller.PrepareCloseAsync();
            if (decision.IsCompleted)
            {
                e.Cancel = !await decision;
                return;
            }

            if (await decision && !_closed)
            {
                // WPF cannot re-enter Close while the original Closing event is active.
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Normal);
                if (!_closed)
                {
                    _closeApproved = true;
                    Close();
                }
            }
        }
        finally
        {
            _closeApproved = false;
            _closePending = false;
            if (!_closed && e.Cancel) Render();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _meterTimer.Stop();
        _statsTimer.Stop();
        _preview.Stop();
        _overlay.Dispose();
        _controller?.Dispose();
        _session.Dispose();
        _audio.Dispose();
        base.OnClosed(e);
    }
}
