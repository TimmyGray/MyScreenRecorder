using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Audio;
using MyScreenRecorder.Capture;
using MyScreenRecorder.Platform.Linux;
using MyScreenRecorder.Recording;
using NAudio.Wave;

namespace MyScreenRecorder.Platform.Linux.TestHost;

internal static class Program
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { internal int Fd; internal short Events; internal short Returned; }
    [DllImport("libc", EntryPoint = "dup2", SetLastError = true)]
    private static extern int Dup2(int oldFd, int newFd);
    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern int Poll(ref PollFd fds, nuint count, int timeout);

    public static int Main(string[] args)
    {
        if (args[0] == "pipe-quit")
        {
            Console.WriteLine("READY");
            var input = Console.ReadLine();
            Console.WriteLine(input == "q" ? "QUIT" : "OTHER");
            return input == "q" ? 0 : 4;
        }
        if (args[0] == "pipe-swap")
        {
            Console.WriteLine("READY");
            if (Console.ReadLine() != "swap") return 2;
            using var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
            if (Dup2(pipe.SafePipeHandle.DangerousGetHandle().ToInt32(), 0) != 0) return 3;
            Console.WriteLine("SWAPPED");
            var fd = new PollFd { Fd = 0, Events = 1 };
            var result = Poll(ref fd, 1, 2200);
            Console.WriteLine(result == 0 ? "EMPTY" : "DATA");
            return result == 0 ? 0 : 4;
        }
        if (args[0] == "pipe-broken")
        {
            var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
            var fd = pipe.ClientSafePipeHandle.DangerousGetHandle().ToInt32();
            using var pinned = LinuxProcessProbe.PinPipe("/proc/self/fd/" + fd);
            if (pinned is null) return 2;
            using var writer = pinned.OpenWriter();
            if (writer is null) return 2;
            pipe.Dispose();
            return writer.WriteQuit() ? 3 : 0;
        }
        return args[0] == "segment" ? RunSegment(args) : RunChild(args);
    }

    private static int RunChild(string[] args)
    {
        var launcher = args[0] switch
        {
            "wrapped" => LinuxChildProcessLauncher.Create(),
            "fallback" => new LinuxChildProcessLauncher(null),
            "fallback-marked" => new LinuxChildProcessLauncher(null),
            _ => throw new ArgumentException("first argument: wrapped, fallback or segment"),
        };
        if (args[0] == "wrapped" && !launcher.UsesParentDeathSignal)
        {
            Console.Error.WriteLine("setpriv with --pdeathsig not found");
            return 2;
        }

        // The parent-death signal is re-sent each time the child moves to another exiting host thread; the idle Linux app has 19 threads.
        for (var i = 0; i < 20; i++)
        {
            new Thread(() => Thread.Sleep(Timeout.Infinite)) { IsBackground = true }.Start();
        }

        var start = new ProcessStartInfo(args[1]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (args[0] == "fallback-marked") launcher.EnableSegmentOwnership(args[2], args[1]);
        foreach (var argument in args.Skip(args[0] == "fallback-marked" ? 3 : 2))
        {
            start.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = start };
        Task.Run(async () =>
        {
            await Task.Delay(10).ConfigureAwait(false);
            launcher.Start(process);
        }).GetAwaiter().GetResult();

        Drain(process.StandardOutput.BaseStream);
        Drain(process.StandardError.BaseStream);
        Console.WriteLine("CHILD " + process.Id);
        Console.ReadLine();
        return 0;
    }

    private static int RunSegment(string[] args)
    {
        var launcher = new ReportingLauncher();
        if (!launcher.UsesParentDeathSignal)
        {
            Console.Error.WriteLine("setpriv with --pdeathsig not found");
            return 2;
        }

        using var audio = new AudioEngine(new SineCaptureFactory());
        audio.SetMic("sine");
        var pipes = new ReportingPipeFactory();
        var target = new CaptureTarget(TargetKind.Region, new Rectangle(1920, 0, 2560, 1440), "MON 2", new[] { 2 });
        var writer = new SegmentWriter(args[1], args[2], 0, target, VideoQuality.P720, AudioQuality.Aac256, audio, args[4], launcher, pipes, new X11Grab(args[3]));
        try
        {
            writer.StartAsync().GetAwaiter().GetResult();
            Console.WriteLine("STARTED " + pipes.FfmpegInput + " " + launcher.LastProcessId);
            Console.ReadLine();
            writer.StopAsync().GetAwaiter().GetResult();
            Console.WriteLine("STOPPED " + writer.FilePath);
            return 0;
        }
        finally
        {
            writer.StopAsync().GetAwaiter().GetResult();
        }
    }

    private static void Drain(Stream stream)
    {
        new Thread(() =>
        {
            try
            {
                stream.CopyTo(Stream.Null);
            }
            catch (IOException)
            {
            }
        }) { IsBackground = true }.Start();
    }

    private sealed class ReportingLauncher : IChildProcessLauncher
    {
        private readonly LinuxChildProcessLauncher _inner = LinuxChildProcessLauncher.Create();

        public bool UsesParentDeathSignal => _inner.UsesParentDeathSignal;

        public int LastProcessId { get; private set; }

        public void Start(Process process)
        {
            _inner.Start(process);
            LastProcessId = process.Id;
        }
    }

    private sealed class ReportingPipeFactory : IAudioPipeFactory
    {
        private readonly UnixSocketPipeFactory _inner = new();

        public string? FfmpegInput { get; private set; }

        public IAudioPipe Create(string sessionId, int index)
        {
            var pipe = _inner.Create(sessionId, index);
            FfmpegInput = pipe.FfmpegInput;
            return pipe;
        }
    }

    private sealed class SineCaptureFactory : IAudioCaptureFactory
    {
        public IAudioCapture Open(string deviceId, bool loopback)
        {
            if (deviceId != "sine")
            {
                throw new ArgumentException("unknown test device", nameof(deviceId));
            }

            return new SineCapture();
        }
    }

    private sealed class SineCapture : IAudioCapture
    {
        private const int Rate = 48000;
        private const int FramesPerChunk = Rate / 100;
        private readonly byte[] _bytes = new byte[FramesPerChunk * 2 * sizeof(float)];
        private volatile bool _running;
        private Thread? _thread;
        private int _frame;

        public WaveFormat Format { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public event Action<byte[], int>? DataAvailable;

        public event Action? Stopped;

        public void Start()
        {
            _running = true;
            _thread = new Thread(Pump) { IsBackground = true, Name = "SineCapture" };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            _thread?.Join(2000);
            _thread = null;
            Stopped?.Invoke();
        }

        public void Dispose() => Stop();

        private void Pump()
        {
            while (_running)
            {
                for (var i = 0; i < FramesPerChunk; i++)
                {
                    var sample = (float)(0.25 * Math.Sin(2 * Math.PI * 440 * (_frame + i) / Rate));
                    var bits = BitConverter.SingleToInt32Bits(sample);
                    BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(i * 8, 4), bits);
                    BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(i * 8 + 4, 4), bits);
                }

                _frame += FramesPerChunk;
                DataAvailable?.Invoke(_bytes, _bytes.Length);
                Thread.Sleep(10);
            }
        }
    }
}
