using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;

namespace MyScreenRecorder.Linux;

internal static class OutputFolderOpener
{
    internal static void Open(string folder)
    {
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        Process.Start(start)?.Dispose();
    }

    internal static string FileUri(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path)) throw new ArgumentException("Expected an absolute path", nameof(path));
        return "file://" + string.Join("/", path.Split('/').Select(Uri.EscapeDataString));
    }

    internal static async Task SelectAsync(string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var connection = new DBusConnection(DBusAddress.Session!);
        try
        {
            await SelectWithDeadlineAsync(
                () => Task.Run(async () => await connection.ConnectAsync()),
                () => Send(connection, FileUri(path)), cancellation);
        }
        finally
        {
            Observe(Task.Run(connection.Dispose));
        }
    }

    internal static async Task SelectWithDeadlineAsync(Func<Task> connect, Func<Task> send, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        deadline.Token.ThrowIfCancellationRequested();
        await WaitObserved(connect(), deadline.Token);
        deadline.Token.ThrowIfCancellationRequested();
        await WaitObserved(send(), deadline.Token);
    }

    private static void Observe(Task task) => _ = task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private static async Task WaitObserved(Task task, CancellationToken token)
    {
        try { await task.WaitAsync(token); }
        finally
        {
            Observe(task);
        }
    }

    private static Task Send(DBusConnection connection, string uri)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(destination: "org.freedesktop.FileManager1", path: "/org/freedesktop/FileManager1", @interface: "org.freedesktop.FileManager1", member: "ShowItems", signature: "ass");
        writer.WriteArray(new[] { uri });
        writer.WriteString(string.Empty);
        return connection.CallMethodAsync(writer.CreateMessage());
    }
}

internal sealed class OpenOperation
{
    private readonly Func<string, CancellationToken, Task> _select;
    private readonly Action<string> _open;
    private readonly Action<Exception> _error;
    private CancellationTokenSource? _current;
    private readonly Action? _changed;

    internal OpenOperation(Func<string, CancellationToken, Task> select, Action<string> open, Action<Exception> error, Action? changed = null)
    {
        _select = select;
        _open = open;
        _error = error;
        _changed = changed;
    }

    internal bool Pending => _current is not null;
    internal void Invalidate()
    {
        var current = _current;
        _current = null;
        current?.Cancel();
    }

    internal async Task RunAsync(string? target, string folder)
    {
        if (Pending) return;
        using var operation = new CancellationTokenSource();
        _current = operation;
        try
        {
            _changed?.Invoke();
            bool fallback = target is null;
            if (target is not null)
            {
                try { await _select(target, operation.Token); }
                catch { fallback = true; }
            }
            if (ReferenceEquals(_current, operation) && fallback) _open(folder);
        }
        catch (Exception error)
        {
            if (ReferenceEquals(_current, operation)) _error(error);
        }
        finally
        {
            if (ReferenceEquals(_current, operation))
            {
                _current = null;
                _changed?.Invoke();
            }
        }
    }
}
