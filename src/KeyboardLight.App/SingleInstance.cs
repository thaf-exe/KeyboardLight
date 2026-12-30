using System.Security.AccessControl;
using System.Security.Principal;

namespace KeyboardLight.App;

/// <summary>
/// Lets one copy run at a time and lets later copies talk to it. The events are opened to the
/// current user explicitly, because the running copy is often elevated and the new one is not.
/// </summary>
sealed class SingleInstance : IDisposable
{
    readonly EventWaitHandle _show, _quit;
    readonly List<RegisteredWaitHandle> _waits = [];

    public bool IsFirst { get; }

    public SingleInstance()
    {
        _show = Open("Show", out var first);
        _quit = Open("Quit", out _);
        IsFirst = first;
    }

    static EventWaitHandle Open(string name, out bool created)
    {
        var access = new EventWaitHandleSecurity();
        access.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User!, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, $@"Local\KeyboardLight.{name}", out created, access);
    }

    /// <summary>Keeps trying to become the first copy while another one closes.</summary>
    public static SingleInstance Wait(TimeSpan limit)
    {
        var until = DateTime.UtcNow + limit;
        while (true)
        {
            var instance = new SingleInstance();
            if (instance.IsFirst || DateTime.UtcNow > until) return instance;
            instance.Dispose();
            Thread.Sleep(100);
        }
    }

    public void AskToShow()
    {
        Native.ShareForeground();
        _show.Set();
    }

    public void AskToQuit() => _quit.Set();

    public void Listen(Action show, Action quit)
    {
        _waits.Add(ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, -1, false));
        _waits.Add(ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => quit(), null, -1, true));
    }

    public void Dispose()
    {
        foreach (var w in _waits) w.Unregister(null);
        _show.Dispose();
        _quit.Dispose();
    }
}
