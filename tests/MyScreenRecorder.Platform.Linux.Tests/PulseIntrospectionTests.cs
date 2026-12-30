using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PulseIntrospectionTests
{
    [Fact]
    public void Native_offsets_match_independent_linux_x64_header_probe()
    {
        Assert.Equal(0, Marshal.OffsetOf<PaSourceInfo>(nameof(PaSourceInfo.Name)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<PaSourceInfo>(nameof(PaSourceInfo.Description)).ToInt32());
        Assert.Equal(308, Marshal.OffsetOf<PaSourceInfo>(nameof(PaSourceInfo.MonitorOfSink)).ToInt32());
        Assert.Equal(344, Marshal.OffsetOf<PaSourceInfo>(nameof(PaSourceInfo.Proplist)).ToInt32());
        Assert.Equal(0, Marshal.OffsetOf<PaSinkInfo>(nameof(PaSinkInfo.Name)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<PaSinkInfo>(nameof(PaSinkInfo.Description)).ToInt32());
        Assert.Equal(312, Marshal.OffsetOf<PaSinkInfo>(nameof(PaSinkInfo.MonitorSourceName)).ToInt32());
        Assert.Equal(48, Marshal.OffsetOf<PaServerInfo>(nameof(PaServerInfo.DefaultSinkName)).ToInt32());
        Assert.Equal(56, Marshal.OffsetOf<PaServerInfo>(nameof(PaServerInfo.DefaultSourceName)).ToInt32());
    }
    [Fact]
    public void Complete_source_copies_utf8_and_releases_resources_once()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.Source("mic", "Микрофон", "sound", uint.MaxValue));
        native.Events.Enqueue(() => native.End(1));
        using (var scope = new PulseIntrospection(native, () => native.Now))
        {
            var row = Assert.Single(scope.Sources());
            Assert.Equal(new PulseSource("mic", "Микрофон", "sound", uint.MaxValue), row);
        }
        Assert.Equal(1, native.OperationUnrefs);
        Assert.Equal(0, native.Cancels);
        Assert.Equal(1, native.Disconnects);
        Assert.Equal(1, native.ContextUnrefs);
        Assert.Equal(1, native.LoopFrees);
    }

    [Fact]
    public void Sink_copies_native_name_utf8_description_and_custom_monitor()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.Sink("sink-id", "Динамики", "custom.monitor"));
        native.Events.Enqueue(() => native.End(1));
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Equal(new PulseSink("sink-id", "Динамики", "custom.monitor"), Assert.Single(scope.Sinks()));
    }

    [Fact]
    public void Null_native_fields_are_copied_as_null()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.Source(null, "Description", "sound", uint.MaxValue));
        native.Events.Enqueue(() => native.Source("name", null, "sound", uint.MaxValue));
        native.Events.Enqueue(() => native.Source("name", "Description", null, uint.MaxValue));
        native.Events.Enqueue(() => native.End(1));
        native.Events.Enqueue(() => native.Sink("sink", "Description", null));
        native.Events.Enqueue(() => native.End(1));
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Equal(new[]
        {
            new PulseSource(null, "Description", "sound", uint.MaxValue),
            new PulseSource("name", null, "sound", uint.MaxValue),
            new PulseSource("name", "Description", null, uint.MaxValue)
        }, scope.Sources());
        Assert.Equal(new PulseSink("sink", "Description", null), Assert.Single(scope.Sinks()));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Partial_list_is_discarded_on_error_or_missing_end(int end)
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.Source("mic", "Mic", "sound", uint.MaxValue));
        native.Events.Enqueue(() => { if (end != 0) native.End(end); else native.Done = true; });
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.OperationUnrefs);
    }

    [Fact]
    public void Callback_conversion_exception_is_contained_and_discards_list()
    {
        using var native = new Fake { PropertyThrows = true };
        native.Events.Enqueue(() => native.Source("mic", "Mic", "sound", uint.MaxValue));
        native.Events.Enqueue(() => native.End(1));
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.OperationUnrefs);
    }

    [Fact]
    public void Timeout_cancels_running_operation_and_frees_scope()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.Now = TimeSpan.FromMilliseconds(500));
        using (var scope = new PulseIntrospection(native, () => native.Now))
            Assert.Throws<TimeoutException>(() => scope.Sources());
        Assert.Equal(1, native.Cancels);
        Assert.Equal(1, native.OperationUnrefs);
        Assert.Equal(1, native.LoopFrees);
        Assert.Equal(500000, native.Timeouts[0]);
    }

    [Fact]
    public void Server_and_sink_share_budget_and_terminal_at_deadline_is_rejected()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromMilliseconds(300); native.ServerResult("mic", "sink"); });
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromMilliseconds(500); native.End(1); });
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Equal("sink", scope.ServerInfo().DefaultSinkName);
        Assert.Throws<TimeoutException>(() => scope.Sinks());
        Assert.Equal(new[] { 500000, 200000 }, native.Timeouts);
    }

    [Fact]
    public void Null_server_and_null_operation_fail_without_leaks()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.ServerNull());
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.ServerInfo());
        native.NullOperation = true;
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.OperationUnrefs);
    }

    [Fact]
    public void Failed_connect_cleans_only_acquired_resources()
    {
        using var native = new Fake { ConnectResult = -1 };
        Assert.Throws<InvalidOperationException>(() => new PulseIntrospection(native, () => native.Now));
        Assert.Equal(0, native.Disconnects);
        Assert.Equal(1, native.ContextUnrefs);
        Assert.Equal(1, native.LoopFrees);
    }

    [Fact]
    public void Null_list_item_and_late_item_after_end_are_rejected()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.NullItem());
        native.Events.Enqueue(() => native.End(1));
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        native.Events.Enqueue(() => { native.End(1); native.NullItem(); });
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(2, native.OperationUnrefs);
    }

    [Fact]
    public void Context_loss_cancels_operation_and_later_scope_is_independent()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => native.State = 5);
        using (var scope = new PulseIntrospection(native, () => native.Now))
            Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.Cancels);
        native.State = 4;
        native.Events.Enqueue(() => native.End(1));
        using (var scope = new PulseIntrospection(native, () => native.Now))
            Assert.Empty(scope.Sources());
        Assert.Equal(2, native.LoopFrees);
    }

    [Fact]
    public void Completion_just_before_deadline_is_accepted()
    {
        using var native = new Fake();
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromTicks(4999999); native.End(1); });
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Empty(scope.Sources());
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void Allocation_failure_releases_only_acquired_handles(int failAt)
    {
        using var native = new Fake { FailAllocation = failAt };
        Assert.Throws<InvalidOperationException>(() => new PulseIntrospection(native, () => native.Now));
        Assert.Equal(failAt >= 1 ? 1 : 0, native.LoopFrees);
        Assert.Equal(0, native.ContextUnrefs);
        Assert.Equal(0, native.Disconnects);
    }

    [Fact]
    public void Connection_and_two_queries_share_one_budget()
    {
        using var native = new Fake { State = 1 };
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromMilliseconds(100); native.State = 4; });
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromMilliseconds(300); native.ServerResult("mic", "sink"); });
        native.Events.Enqueue(() => { native.Now = TimeSpan.FromTicks(4999999); native.End(1); });
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Equal("sink", scope.ServerInfo().DefaultSinkName);
        Assert.Empty(scope.Sinks());
        Assert.Equal(new[] { 500000, 400000, 200000 }, native.Timeouts);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void Failed_wait_stage_cancels_and_releases(int stage)
    {
        using var native = new Fake { FailWait = stage };
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.Cancels);
        Assert.Equal(1, native.OperationUnrefs);
    }

    [Fact]
    public void Cancelled_operation_is_rejected_and_released()
    {
        using var native = new Fake { Cancelled = true };
        using var scope = new PulseIntrospection(native, () => native.Now);
        Assert.Throws<InvalidOperationException>(() => scope.Sources());
        Assert.Equal(1, native.OperationUnrefs);
    }

    [Theory]
    [InlineData("state")] [InlineData("cancel")] [InlineData("disconnect")] [InlineData("context")]
    public void Missing_symbol_does_not_skip_other_releases(string stage)
    {
        using var native = new Fake { MissingSymbol = stage, FailWait = stage == "cancel" ? 0 : -1 };
        if (stage == "state" || stage == "cancel")
        {
            using var scope = new PulseIntrospection(native, () => native.Now);
            Assert.Throws<EntryPointNotFoundException>(() => scope.Sources());
            Assert.Equal(1, native.OperationUnrefs);
        }
        else
        {
            var scope = new PulseIntrospection(native, () => native.Now);
            Assert.Throws<EntryPointNotFoundException>(() => scope.Dispose());
            Assert.Equal(1, native.LoopFrees);
            if (stage == "disconnect") Assert.Equal(1, native.ContextUnrefs);
        }
    }

    private sealed class Fake : IPulseNative, IDisposable
    {
        private readonly List<IntPtr> _allocated = new();
        private PulseListCallback? _list;
        private PulseServerCallback? _server;
        private IntPtr _property;
        public readonly Queue<Action> Events = new();
        public readonly List<int> Timeouts = new();
        public TimeSpan Now;
        public bool Done, NullOperation, PropertyThrows;
        public int ConnectResult, Cancels, OperationUnrefs, Disconnects, ContextUnrefs, LoopFrees;
        public int State = 4, FailAllocation = -1, FailWait = -1;
        public bool Cancelled;
        public string? MissingSymbol;
        private static readonly IntPtr Handle = new(1);
        public IntPtr MainloopNew() => FailAllocation == 0 ? IntPtr.Zero : Handle;
        public IntPtr MainloopApi(IntPtr loop) => FailAllocation == 1 ? IntPtr.Zero : Handle;
        public IntPtr ContextNew(IntPtr api) => FailAllocation == 2 ? IntPtr.Zero : Handle;
        public int Connect(IntPtr context) => ConnectResult;
        public int ContextState(IntPtr context) => State;
        public int Prepare(IntPtr loop, int timeoutMicroseconds)
        {
            if (FailWait >= 0) Assert.Empty(Timeouts);
            Timeouts.Add(timeoutMicroseconds);
            return FailWait == 0 ? -1 : 0;
        }
        public int Poll(IntPtr loop)
        {
            Assert.NotEqual(0, FailWait);
            return FailWait == 1 ? -1 : 0;
        }
        public int Dispatch(IntPtr loop)
        {
            Assert.NotEqual(0, FailWait);
            Assert.NotEqual(1, FailWait);
            if (FailWait == 2) return -1;
            Assert.NotEmpty(Events);
            Events.Dequeue()();
            return 0;
        }
        public IntPtr Sources(IntPtr context, PulseListCallback callback) { _list = callback; Done = false; return NullOperation ? IntPtr.Zero : Handle; }
        public IntPtr Sinks(IntPtr context, PulseListCallback callback) => Sources(context, callback);
        public IntPtr Server(IntPtr context, PulseServerCallback callback) { _server = callback; Done = false; return NullOperation ? IntPtr.Zero : Handle; }
        public IntPtr Property(IntPtr properties) => PropertyThrows ? throw new InvalidOperationException() : _property;
        public int OperationState(IntPtr operation) => MissingSymbol == "state" ? throw new EntryPointNotFoundException() : Cancelled ? 2 : Done ? 1 : 0;
        public void Cancel(IntPtr operation) { Cancels++; if (MissingSymbol == "cancel") throw new EntryPointNotFoundException(); }
        public void UnrefOperation(IntPtr operation) => OperationUnrefs++;
        public void Disconnect(IntPtr context) { Disconnects++; if (MissingSymbol == "disconnect") throw new EntryPointNotFoundException(); }
        public void UnrefContext(IntPtr context) { ContextUnrefs++; if (MissingSymbol == "context") throw new EntryPointNotFoundException(); }
        public void FreeMainloop(IntPtr loop) => LoopFrees++;
        public void NullItem() => _list!(Handle, IntPtr.Zero, 0, IntPtr.Zero);
        public void End(int eol) { _list!(Handle, IntPtr.Zero, eol, IntPtr.Zero); Done = true; }
        public void ServerNull() { _server!(Handle, IntPtr.Zero, IntPtr.Zero); Done = true; }
        public void Source(string? name, string? description, string? deviceClass, uint monitor)
        {
            _property = String(deviceClass);
            var info = new PaSourceInfo { Name = String(name), Description = String(description), MonitorOfSink = monitor, Proplist = deviceClass is null ? IntPtr.Zero : Handle };
            _list!(Handle, Structure(info), 0, IntPtr.Zero);
        }
        public void Sink(string? name, string? description, string? monitor)
        {
            var info = new PaSinkInfo
            {
                Name = String(name),
                Description = String(description),
                MonitorSourceName = String(monitor)
            };
            _list!(Handle, Structure(info), 0, IntPtr.Zero);
        }
        public void ServerResult(string source, string sink)
        {
            var info = new PaServerInfo { DefaultSourceName = String(source), DefaultSinkName = String(sink) };
            _server!(Handle, Structure(info), IntPtr.Zero);
            Done = true;
        }
        private IntPtr String(string? value)
        {
            if (value is null) return IntPtr.Zero;
            var ptr = Marshal.StringToCoTaskMemUTF8(value);
            _allocated.Add(ptr);
            return ptr;
        }
        private IntPtr Structure<T>(T value) where T : struct
        {
            var ptr = Marshal.AllocCoTaskMem(Marshal.SizeOf<T>());
            _allocated.Add(ptr);
            Marshal.StructureToPtr(value, ptr, false);
            return ptr;
        }
        public void Dispose() { foreach (var ptr in _allocated) Marshal.FreeCoTaskMem(ptr); }
    }

}
