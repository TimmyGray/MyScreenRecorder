using System;
using System.Threading.Tasks;

namespace MyScreenRecorder.Linux;

internal sealed class PreviewStartTransition
{
    private int _revision;
    internal bool Pending { get; private set; }

    internal void Invalidate() => _revision++;

    internal async Task<bool> RunAsync(Func<bool> eligible, Func<bool> hide, Func<bool> clear,
        Func<Task> rendered, Func<Task> start, Action refresh)
    {
        if (Pending) return false;
        Pending = true;
        var revision = _revision;
        Task operation;
        try
        {
            if (!eligible() || !hide()) return false;
            bool hadFrame = clear();
            refresh();
            if (hadFrame) await rendered();
            if (revision != _revision || !eligible()) return false;
            operation = start();
        }
        finally
        {
            Pending = false;
            refresh();
        }
        await operation;
        return true;
    }
}
