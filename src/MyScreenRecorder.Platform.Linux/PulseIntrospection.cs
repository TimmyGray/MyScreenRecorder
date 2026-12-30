using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MyScreenRecorder.Platform.Linux;

[StructLayout(LayoutKind.Explicit)]
internal struct PaSourceInfo
{
    [FieldOffset(0)] public IntPtr Name;
    [FieldOffset(16)] public IntPtr Description;
    [FieldOffset(308)] public uint MonitorOfSink;
    [FieldOffset(344)] public IntPtr Proplist;
}

[StructLayout(LayoutKind.Explicit)]
internal struct PaSinkInfo
{
    [FieldOffset(0)] public IntPtr Name;
    [FieldOffset(16)] public IntPtr Description;
    [FieldOffset(312)] public IntPtr MonitorSourceName;
}

[StructLayout(LayoutKind.Explicit)]
internal struct PaServerInfo
{
    [FieldOffset(48)] public IntPtr DefaultSinkName;
    [FieldOffset(56)] public IntPtr DefaultSourceName;
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate void PulseListCallback(IntPtr context, IntPtr info, int eol, IntPtr userdata);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate void PulseServerCallback(IntPtr context, IntPtr info, IntPtr userdata);

internal interface IPulseNative
{
    IntPtr MainloopNew();
    IntPtr MainloopApi(IntPtr loop);
    IntPtr ContextNew(IntPtr api);
    int Connect(IntPtr context);
    int ContextState(IntPtr context);
    int Prepare(IntPtr loop, int timeoutMicroseconds);
    int Poll(IntPtr loop);
    int Dispatch(IntPtr loop);
    IntPtr Sources(IntPtr context, PulseListCallback callback);
    IntPtr Sinks(IntPtr context, PulseListCallback callback);
    IntPtr Server(IntPtr context, PulseServerCallback callback);
    IntPtr Property(IntPtr properties);
    int OperationState(IntPtr operation);
    void Cancel(IntPtr operation);
    void UnrefOperation(IntPtr operation);
    void Disconnect(IntPtr context);
    void UnrefContext(IntPtr context);
    void FreeMainloop(IntPtr loop);
}

/// <summary>
/// Owns one synchronous libpulse query scope on its calling thread. All waits share a monotonic 500 ms deadline;
/// incomplete results throw and acquired native objects are released when the scope is disposed.
/// </summary>
internal sealed class PulseIntrospection : IPulseIntrospection
{
    private const int ContextConnecting = 1;
    private const int ContextSettingName = 3;
    private const int ContextReady = 4;
    private const int OperationRunning = 0;
    private const int OperationDone = 1;
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(500);
    private readonly IPulseNative _native;
    private readonly Func<TimeSpan> _now;
    private readonly TimeSpan _deadline;
    private IntPtr _loop;
    private IntPtr _context;
    private bool _connected;
    private bool _disposed;

    public PulseIntrospection() : this(new PulseNative(), () => Stopwatch.GetElapsedTime(0)) { }

    internal PulseIntrospection(IPulseNative native, Func<TimeSpan> now)
    {
        _native = native;
        _now = now;
        _deadline = now() + Budget;
        try
        {
            CheckDeadline();
            _loop = Require(_native.MainloopNew());
            var api = Require(_native.MainloopApi(_loop));
            _context = Require(_native.ContextNew(api));
            CheckDeadline();
            if (_native.Connect(_context) < 0) throw new InvalidOperationException();
            _connected = true;
            while (true)
            {
                CheckDeadline();
                int state = _native.ContextState(_context);
                if (state == ContextReady) break;
                if (state < ContextConnecting || state > ContextSettingName) throw new InvalidOperationException();
                Iterate();
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IReadOnlyList<PulseSource> Sources()
    {
        var rows = new List<PulseSource>();
        RunList(_native.Sources, ptr =>
        {
            var info = Marshal.PtrToStructure<PaSourceInfo>(ptr);
            var deviceClass = info.Proplist == IntPtr.Zero ? null : Text(_native.Property(info.Proplist));
            rows.Add(new PulseSource(Text(info.Name), Text(info.Description), deviceClass, info.MonitorOfSink));
        });
        return rows;
    }

    public IReadOnlyList<PulseSink> Sinks()
    {
        var rows = new List<PulseSink>();
        RunList(_native.Sinks, ptr =>
        {
            var info = Marshal.PtrToStructure<PaSinkInfo>(ptr);
            rows.Add(new PulseSink(Text(info.Name), Text(info.Description), Text(info.MonitorSourceName)));
        });
        return rows;
    }

    public PulseServer ServerInfo()
    {
        PulseServer result = default;
        bool called = false;
        bool failed = false;
        PulseServerCallback callback = (_, ptr, _) =>
        {
            try
            {
                if (called || ptr == IntPtr.Zero) { failed = true; return; }
                called = true;
                var info = Marshal.PtrToStructure<PaServerInfo>(ptr);
                result = new PulseServer(Text(info.DefaultSourceName), Text(info.DefaultSinkName));
            }
            catch (Exception) { failed = true; }
        };
        try { RunOperation(() => _native.Server(_context, callback), () => called && !failed); }
        finally { GC.KeepAlive(callback); }
        return result;
    }

    private void RunList(Func<IntPtr, PulseListCallback, IntPtr> start, Action<IntPtr> add)
    {
        bool complete = false;
        bool failed = false;
        PulseListCallback callback = (_, ptr, eol, _) =>
        {
            try
            {
                if (complete || failed) { failed = true; return; }
                if (eol < 0) { failed = true; return; }
                if (eol > 0) { complete = true; return; }
                if (ptr == IntPtr.Zero) { failed = true; return; }
                add(ptr);
            }
            catch (Exception) { failed = true; }
        };
        try { RunOperation(() => start(_context, callback), () => complete && !failed); }
        finally { GC.KeepAlive(callback); }
    }

    private void RunOperation(Func<IntPtr> start, Func<bool> completed)
    {
        CheckReady();
        IntPtr operation = IntPtr.Zero;
        bool done = false;
        try
        {
            operation = Require(start());
            while (true)
            {
                CheckReady();
                int state = _native.OperationState(operation);
                if (state == OperationDone)
                {
                    done = true;
                    break;
                }
                if (state != OperationRunning) throw new InvalidOperationException();
                Iterate();
            }
            CheckReady();
            if (!completed()) throw new InvalidOperationException();
        }
        finally
        {
            if (operation != IntPtr.Zero)
            {
                try { if (!done) _native.Cancel(operation); }
                finally { _native.UnrefOperation(operation); }
            }
        }
    }

    private void Iterate()
    {
        var remaining = _deadline - _now();
        if (remaining <= TimeSpan.Zero) throw new TimeoutException();
        int micros = (int)Math.Min(int.MaxValue, Math.Ceiling(remaining.TotalMicroseconds));
        if (_native.Prepare(_loop, micros) < 0 || _native.Poll(_loop) < 0 || _native.Dispatch(_loop) < 0)
            throw new InvalidOperationException();
    }

    private void CheckDeadline()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(PulseIntrospection));
        if (_now() >= _deadline) throw new TimeoutException();
    }
    private void CheckReady()
    {
        CheckDeadline();
        if (_native.ContextState(_context) != ContextReady) throw new InvalidOperationException();
    }
    private static IntPtr Require(IntPtr ptr) => ptr != IntPtr.Zero ? ptr : throw new InvalidOperationException();
    private static string? Text(IntPtr ptr) => ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(ptr);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_connected) _native.Disconnect(_context);
        }
        finally
        {
            try { if (_context != IntPtr.Zero) _native.UnrefContext(_context); }
            finally { if (_loop != IntPtr.Zero) _native.FreeMainloop(_loop); }
        }
    }
}

internal sealed class PulseNative : IPulseNative
{
    private const string Library = "libpulse.so.0";
    private const int NoAutoSpawn = 1;
    public IntPtr MainloopNew() => pa_mainloop_new();
    public IntPtr MainloopApi(IntPtr loop) => pa_mainloop_get_api(loop);
    public IntPtr ContextNew(IntPtr api) => pa_context_new(api, "MyScreenRecorder");
    public int Connect(IntPtr context) => pa_context_connect(context, IntPtr.Zero, NoAutoSpawn, IntPtr.Zero);
    public int ContextState(IntPtr context) => pa_context_get_state(context);
    public int Prepare(IntPtr loop, int timeoutMicroseconds) => pa_mainloop_prepare(loop, timeoutMicroseconds);
    public int Poll(IntPtr loop) => pa_mainloop_poll(loop);
    public int Dispatch(IntPtr loop) => pa_mainloop_dispatch(loop);
    public IntPtr Sources(IntPtr context, PulseListCallback callback) => pa_context_get_source_info_list(context, callback, IntPtr.Zero);
    public IntPtr Sinks(IntPtr context, PulseListCallback callback) => pa_context_get_sink_info_list(context, callback, IntPtr.Zero);
    public IntPtr Server(IntPtr context, PulseServerCallback callback) => pa_context_get_server_info(context, callback, IntPtr.Zero);
    public IntPtr Property(IntPtr properties) => pa_proplist_gets(properties, "device.class");
    public int OperationState(IntPtr operation) => pa_operation_get_state(operation);
    public void Cancel(IntPtr operation) => pa_operation_cancel(operation);
    public void UnrefOperation(IntPtr operation) => pa_operation_unref(operation);
    public void Disconnect(IntPtr context) => pa_context_disconnect(context);
    public void UnrefContext(IntPtr context) => pa_context_unref(context);
    public void FreeMainloop(IntPtr loop) => pa_mainloop_free(loop);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_mainloop_new();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_mainloop_get_api(IntPtr loop);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void pa_mainloop_free(IntPtr loop);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_mainloop_prepare(IntPtr loop, int timeout);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_mainloop_poll(IntPtr loop);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_mainloop_dispatch(IntPtr loop);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_context_new(IntPtr api, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_context_connect(IntPtr context, IntPtr server, int flags, IntPtr api);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_context_get_state(IntPtr context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void pa_context_disconnect(IntPtr context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void pa_context_unref(IntPtr context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_context_get_source_info_list(IntPtr context, PulseListCallback callback, IntPtr userdata);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_context_get_sink_info_list(IntPtr context, PulseListCallback callback, IntPtr userdata);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_context_get_server_info(IntPtr context, PulseServerCallback callback, IntPtr userdata);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr pa_proplist_gets(IntPtr properties, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int pa_operation_get_state(IntPtr operation);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void pa_operation_cancel(IntPtr operation);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void pa_operation_unref(IntPtr operation);
}
