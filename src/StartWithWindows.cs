using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Xml.Linq;
using Microsoft.Win32;

namespace LiveWallpaper;

/// <summary>
/// "Start with Windows". Preferably a Task Scheduler task that runs at this user's sign-in: Windows starts those at
/// once, while programs in the Run key are held back for several seconds after the desktop appears. If the task
/// cannot be made (some PCs forbid it), the Run key is used instead.
/// </summary>
static class StartWithWindows
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "LiveWallpaper";
    static readonly WindowsIdentity me = WindowsIdentity.GetCurrent();
    static readonly string task = "LiveWallpaper-" + me.User!.Value; // one per user: the task folder is shared
    static string Exe => Environment.ProcessPath!;

    /// <summary>The exe that starts with Windows (by task or Run key), or null.</summary>
    public static string? Target() => TaskTarget() ?? RunTarget();

    public static bool IsThisCopy() => string.Equals(Target(), Exe, StringComparison.OrdinalIgnoreCase);

    public static void Enable()
    {
        if (CreateTask()) DeleteRun();
        else
        {
            DeleteTask();
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            k.SetValue(RunName, $"\"{Exe}\" --tray");
        }
    }

    public static void Disable() { DeleteTask(); DeleteRun(); }

    /// <summary>For the uninstaller: stops this copy starting with Windows, and leaves any other copy's entry alone.</summary>
    public static void RemoveThisCopy()
    {
        if (string.Equals(TaskTarget(), Exe, StringComparison.OrdinalIgnoreCase)) DeleteTask();
        if (string.Equals(RunTarget(), Exe, StringComparison.OrdinalIgnoreCase)) DeleteRun();
    }

    /// <summary>Earlier versions used the Run key: move this copy's entry to the faster task.</summary>
    public static void Upgrade()
    {
        if (string.Equals(RunTarget(), Exe, StringComparison.OrdinalIgnoreCase) && TaskTarget() is null && CreateTask()) DeleteRun();
    }

    static string? RunTarget()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        if (k?.GetValue(RunName) is not string v) return null;
        v = v.Trim();
        return v.StartsWith('"') ? v[1..Math.Max(1, v.IndexOf('"', 1))] : v.Split(' ')[0];
    }

    static void DeleteRun()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        k?.DeleteValue(RunName, false);
    }

    static string? TaskTarget()
    {
        var (code, xml) = Schtasks($"/query /tn \"{task}\" /xml");
        if (code != 0) return null;
        try
        {
            var ns = XNamespace.Get("http://schemas.microsoft.com/windows/2004/02/mit/task");
            return XDocument.Parse(xml).Descendants(ns + "Command").FirstOrDefault()?.Value.Trim('"');
        }
        catch (System.Xml.XmlException) { return null; }
    }

    static bool CreateTask()
    {
        string E(string s) => SecurityElement.Escape(s);
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Starts Live Wallpaper when you sign in.</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{E(me.Name)}</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{E(me.User!.Value)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>"{E(Exe)}"</Command><Arguments>--tray</Arguments></Exec></Actions>
            </Task>
            """;
        string file = Path.Combine(Path.GetTempPath(), $"livewallpaper-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
            return Schtasks($"/create /tn \"{task}\" /xml \"{file}\" /f").Code == 0
                && string.Equals(TaskTarget(), Exe, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    static void DeleteTask() { if (TaskTarget() is not null) Schtasks($"/delete /tn \"{task}\" /f"); }

    static (int Code, string Output) Schtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            })!;
            var output = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(15000)) { p.Kill(); return (-1, ""); }
            return (p.ExitCode, output.Result);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return (-1, ""); }
    }
}
