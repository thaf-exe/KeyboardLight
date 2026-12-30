using System.Runtime.InteropServices;

namespace KeyboardLight.App;

static class Native
{
    /// <summary>Lets the copy that is already running bring its window to the front.</summary>
    public static void ShareForeground() => AllowSetForegroundWindow(-1);

    /// <summary>
    /// Explorer broadcasts this message when it (re)starts. Windows hides it from elevated programs
    /// by default, which would lose the tray icon for good.
    /// </summary>
    public static void LetExplorerRestoreTrayIcon() => ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), 1);

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilter(uint message, uint flag);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
}
