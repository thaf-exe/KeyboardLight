using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;

namespace KeyboardLight.App;

/// <summary>
/// Scheduled tasks that start the installed app elevated without a prompt. They are only ever
/// created for the copy in Program Files: an elevated task pointing at a folder that any program
/// can write to would let malware gain admin rights.
/// </summary>
static class StartupTasks
{
    const string LaunchTask = "KeyboardLight", LogonTask = "KeyboardLight at sign-in";

    static string ExePath => Environment.ProcessPath!;

    public static bool IsInstalled => ExePath.StartsWith(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static bool StartsAtLogon => IsInstalled && Schtasks(false, "/query", "/tn", LogonTask);

    public static bool TryLaunchElevated() => IsInstalled && Schtasks(false, "/run", "/tn", LaunchTask);

    public static bool Install() => IsInstalled && Create(LaunchTask, "--elevated", atLogon: false);

    public static bool SetStartAtLogon(bool on) => IsInstalled &&
        (on ? Create(LogonTask, "--elevated --background", atLogon: true) : Schtasks(true, "/delete", "/tn", LogonTask, "/f"));

    static bool Create(string name, string arguments, bool atLogon)
    {
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var trigger = atLogon ? $"<LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger>" : "";
        // schtasks' own defaults would stop the app on battery power and after three days.
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers>{trigger}</Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(ExePath)}</Command><Arguments>{arguments}</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try { return Schtasks(true, "/create", "/tn", name, "/xml", file, "/f"); }
        finally { File.Delete(file); }
    }

    static bool Schtasks(bool needsAdmin, params string[] arguments)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
        {
            CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
        };
        if (needsAdmin && !Environment.IsPrivilegedProcess) { info.UseShellExecute = true; info.Verb = "runas"; }
        try
        {
            using var p = Process.Start(info)!;
            return p.WaitForExit(30000) && p.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // admin prompt declined
    }
}
