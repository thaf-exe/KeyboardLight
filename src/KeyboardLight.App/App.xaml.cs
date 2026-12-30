using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using KeyboardLight.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace KeyboardLight.App;

/// <summary>
/// Command line: --keep-vantage  do not close Vantage this time
///               --background    start in the tray without opening the window
///               --quit          ask the running copy to exit
///               --install-tasks create the no-prompt launch task (used by Install.ps1)
/// --elevated is added internally when the app restarts itself with admin rights.
/// </summary>
public partial class App : Application
{
    SingleInstance? _instance;
    Engine? _engine;
    Settings _settings = new();
    Forms.NotifyIcon? _tray;
    MainWindow? _window;
    Task _closing = Task.CompletedTask;
    bool _signingOut;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) =>
        {
            x.Handled = true;
            Fail(x.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { Log.Write($"{x.ExceptionObject}"); _engine?.Dispose(); };
        if (e.Args.Contains("--install-tasks")) { Shutdown(StartupTasks.Install() ? 0 : 1); return; }

        var elevated = e.Args.Contains("--elevated");
        var instance = SingleInstance.Wait(TimeSpan.FromSeconds(elevated ? 5 : 0));
        if (e.Args.Contains("--quit"))
        {
            if (!instance.IsFirst) instance.AskToQuit();
            instance.Dispose();
            Shutdown();
            return;
        }
        if (!instance.IsFirst)
        {
            instance.AskToShow();
            instance.Dispose();
            // If the other copy was already on its way out it won't answer, so take its place.
            instance = SingleInstance.Wait(TimeSpan.FromSeconds(2));
            if (!instance.IsFirst) { instance.Dispose(); Shutdown(); return; }
        }

        try { _settings = Settings.Load(Settings.DefaultPath); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            instance.Dispose();
            Fail(x);
            return;
        }
        var close = _settings.CloseVantage && !e.Args.Contains("--keep-vantage") && Vantage.IsRunning();
        string? note = null;
        if (close && !Environment.IsPrivilegedProcess)
        {
            // Vantage's service runs as SYSTEM, so closing it needs admin rights. The elevated
            // copy waits for this one to let go of the instance handles.
            if (!elevated && (StartupTasks.TryLaunchElevated() || RelaunchElevated())) { instance.Dispose(); Shutdown(); return; }
            close = false;
            note = "Vantage is still open because admin permission was not given.";
        }

        _instance = instance;
        SessionEnding += (_, _) => _signingOut = true;

        _engine = new Engine();
        _engine.Failed += x => Log.Write($"Lighting error: {x}");
        _engine.Apply(_settings);
        _engine.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _window = new MainWindow(_engine, _settings) { VantageNote = note };
        _window.StateApplied += RefreshTray;
        BuildTray();
        _instance.Listen(() => Dispatcher.BeginInvoke(ShowWindow), () => Dispatcher.BeginInvoke(() => Shutdown()));
        // At sign-in Vantage often starts after this app, so keep an eye out for a while.
        if (close || (_settings.CloseVantage && e.Args.Contains("--background") && Environment.IsPrivilegedProcess))
            CloseVantage(watch: e.Args.Contains("--background"));
        if (!e.Args.Contains("--background")) ShowWindow();
    }

    void Fail(Exception x)
    {
        Log.Write(x.ToString());
        MessageBox.Show($"Something went wrong and Keyboard Light has to close.\n\n{x.Message}\n\nDetails: {Log.FilePath}", "Keyboard Light", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }

    async void CloseVantage(bool watch)
    {
        try
        {
            var until = DateTime.UtcNow.AddMinutes(watch ? 3 : 0);
            do
            {
                if (Vantage.IsRunning())
                {
                    _window!.VantageNote = "Closing Vantage…";
                    _closing = Task.Run(Vantage.Close);
                    await _closing;
                    _window.VantageNote = null;
                }
                if (watch) await Task.Delay(5000);
            }
            while (DateTime.UtcNow < until && !Dispatcher.HasShutdownStarted);
        }
        catch (Exception x) when (x is InvalidOperationException or Win32Exception)
        {
            Log.Write($"Closing Vantage failed: {x}");
            _window!.VantageNote = $"Vantage could not be closed: {x.Message}";
        }
    }

    void BuildTray()
    {
        using var icon = GetResourceStream(new Uri("Assets/app.ico", UriKind.Relative)).Stream;
        var menu = new Forms.ContextMenuStrip();
        Native.LetExplorerRestoreTrayIcon();
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowWindow(); };
        menu.Opening += (_, _) => FillTrayMenu(menu);
        FillTrayMenu(menu);
        RefreshTray();
    }

    void FillTrayMenu(Forms.ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add("Open Keyboard Light", null, (_, _) => ShowWindow());
        menu.Items.Add(new Forms.ToolStripMenuItem("Lights on", null, (_, _) => _window!.SetLights(!_settings.LightsOn)) { Checked = _settings.LightsOn });
        var effects = new Forms.ToolStripMenuItem("Pattern");
        void Add(string id, string name) => effects.DropDownItems.Add(
            new Forms.ToolStripMenuItem(name.Replace("&", "&&"), null, (_, _) => _window!.Activate(id)) { Checked = _settings.Active == id });
        foreach (var x in EffectCatalog.All) Add(x.Id, x.Name);
        if (_settings.Designs.Count > 0) effects.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var d in _settings.Designs) Add(d.Id, d.Name);
        menu.Items.Add(effects);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
    }

    void RefreshTray()
    {
        var name = EffectCatalog.Find(_settings.Active)?.Name ?? _settings.FindDesign(_settings.Active)?.Name ?? "";
        var text = "Keyboard Light: " + (_settings.LightsOn ? name : "lights off");
        _tray!.Text = text.Length > 60 ? text[..60] : text;
    }

    void ShowWindow()
    {
        _window!.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        // Windows opens it behind other programs when it is started by a task or a second copy.
        _window.Topmost = true;
        _window.Activate();
        _window.Topmost = false;
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _engine?.Reconnect();
    }

    static bool RelaunchElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--elevated") { UseShellExecute = true, Verb = "runas" })?.Dispose();
            return true;
        }
        catch (Win32Exception) { return false; } // prompt declined
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _window?.SaveNow();
        _engine?.Dispose();
        _tray?.Dispose();
        try
        {
            ((IAsyncResult)_closing).AsyncWaitHandle.WaitOne();
            if (Vantage.StoppedByUs && _settings.RestartVantageOnExit && !_signingOut) Vantage.Restart();
        }
        catch (Exception x) when (x is InvalidOperationException or Win32Exception)
        {
            Log.Write($"Restarting Vantage failed: {x.Message}");
        }
        _instance?.Dispose();
        base.OnExit(e);
    }
}
