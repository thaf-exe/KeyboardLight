using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;

namespace KeyboardLight.Core;

/// <summary>
/// Closes Lenovo Vantage for this session only. The service's startup type is not changed,
/// and LenovoFnAndFunctionKeys (Fn hotkeys and on-screen indicators) is never touched.
/// </summary>
public static class Vantage
{
    const string ServiceName = "LenovoVantageService";
    const string ProcessPrefix = "LenovoVantage"; // the app, the service and its "LenovoVantage-(…Addin)" hosts

    public static bool IsRunning()
    {
        var processes = Processes();
        foreach (var p in processes) p.Dispose();
        return processes.Count > 0;
    }

    /// <summary>True once this app has stopped the service, so it knows to start it again.</summary>
    public static bool StoppedByUs { get; private set; }

    /// <summary>Needs administrator rights.</summary>
    public static void Close()
    {
        try
        {
            using var service = new ServiceController(ServiceName);
            // Right after sign-in the service may still be starting, and refuses to stop until it is up.
            if (service.Status == ServiceControllerStatus.StartPending) WaitFor(service, ServiceControllerStatus.Running, 30);
            service.Refresh();
            if (service.Status != ServiceControllerStatus.Stopped)
            {
                if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
                StoppedByUs = true;
                WaitFor(service, ServiceControllerStatus.Stopped, 15);
            }
        }
        catch (InvalidOperationException e) when (e.InnerException is Win32Exception { NativeErrorCode: 1060 }) { } // not installed

        // Also ends a service process that hung while stopping.
        foreach (var p in Processes())
            using (p)
            {
                try { p.Kill(); p.WaitForExit(3000); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // already gone, or protected
            }
        if (IsRunning()) throw new InvalidOperationException("Some of its processes did not stop.");
    }

    static void WaitFor(ServiceController service, ServiceControllerStatus status, int seconds)
    {
        try { service.WaitForStatus(status, TimeSpan.FromSeconds(seconds)); }
        catch (System.ServiceProcess.TimeoutException) { }
    }

    public static void Restart()
    {
        using var service = new ServiceController(ServiceName);
        if (service.Status == ServiceControllerStatus.StopPending) WaitFor(service, ServiceControllerStatus.Stopped, 10);
        service.Refresh();
        if (service.Status == ServiceControllerStatus.Stopped) service.Start();
        StoppedByUs = false;
    }

    static List<Process> Processes()
    {
        var found = new List<Process>();
        foreach (var p in Process.GetProcesses())
            if (p.ProcessName.StartsWith(ProcessPrefix, StringComparison.OrdinalIgnoreCase)) found.Add(p);
            else p.Dispose();
        return found;
    }
}
