using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Awwab.Services;

/// The .exe installs itself for the current user (no admin, no separate setup): it copies itself to
/// %LocalAppData%\Programs\Awwab, adds a Start menu shortcut, starts with Windows, and shows up in
/// "Installed apps" so it can be removed from there.
public static class Installer
{
    public const string AppName = "أوّاب";
    private const string RunValue = "Awwab";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Awwab";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string Version => typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Awwab");

    public static string InstalledExe => Path.Combine(InstallDir, "Awwab.exe");

    private static string StartMenuShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    private static string DesktopShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    private static string CurrentExe => Environment.ProcessPath ?? "";

    public static bool IsInstalledCopy =>
        string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    /// Copies this exe into place (replacing an older copy) and registers it. False if it could not.
    public static bool Install()
    {
        try
        {
            Directory.CreateDirectory(InstallDir);
            StopOtherCopies();
            ReplaceOldName();
            File.Copy(CurrentExe, InstalledExe, overwrite: true);
            CreateShortcut(StartMenuShortcut, InstalledExe);
            CreateShortcut(DesktopShortcut, InstalledExe);
            SetStartWithWindows(true);

            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            key.SetValue("DisplayName", "أوّاب — مواقيت الصلاة والأذان");
            key.SetValue("DisplayIcon", InstalledExe);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", AppName);
            key.SetValue("InstallLocation", InstallDir);
            key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{InstalledExe}\" --uninstall --quiet");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void SetStartWithWindows(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) key.SetValue(RunValue, $"\"{InstalledExe}\" --background");
            else key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
        catch (Exception) { }
    }

    public static void Uninstall(bool quiet)
    {
        var answer = quiet ? System.Windows.MessageBoxResult.Yes : System.Windows.MessageBox.Show("تشيل «أوّاب» من الجهاز؟", AppName,
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No, System.Windows.MessageBoxOptions.RtlReading);
        if (answer != System.Windows.MessageBoxResult.Yes) return;

        StopOtherCopies();
        SetStartWithWindows(false);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch (Exception) { }
        try { File.Delete(StartMenuShortcut); } catch (Exception) { }
        try { File.Delete(DesktopShortcut); } catch (Exception) { }
        try { Directory.Delete(Core.Settings.Folder, recursive: true); } catch (Exception) { }

        // This exe may be the installed one, so the folder goes once it has exited
        // (ping waits; `timeout` refuses to run without a console).
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"{InstallDir}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
        if (quiet) return;
        System.Windows.MessageBox.Show("اتشال «أوّاب» من الجهاز.", AppName, System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information, System.Windows.MessageBoxResult.OK, System.Windows.MessageBoxOptions.RtlReading);
    }

    /// Before 3.0 the app was called "صلاة" (Salah): take over its settings and remove that copy.
    private static void ReplaceOldName()
    {
        string programs = Path.GetDirectoryName(InstallDir)!, oldDir = Path.Combine(programs, "Salah");
        if (!File.Exists(Path.Combine(oldDir, "Salah.exe"))) return;
        try
        {
            var old = Path.Combine(Path.GetDirectoryName(Core.Settings.Folder)!, "Salah");
            foreach (var name in new[] { "settings.json", "today.json" })
                if (File.Exists(Path.Combine(old, name)) && !File.Exists(Path.Combine(Core.Settings.Folder, name)))
                    File.Copy(Path.Combine(old, name), Path.Combine(Core.Settings.Folder, name));
            Directory.Delete(oldDir, recursive: true);
            File.Delete(Path.Combine(Path.GetDirectoryName(StartMenuShortcut)!, "صلاة.lnk"));
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            run.DeleteValue("Salah", throwOnMissingValue: false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Salah", throwOnMissingSubKey: false);
        }
        catch (Exception) { /* the old copy can still be removed from Installed apps */ }
    }

    private static void StopOtherCopies()
    {
        int me = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("Salah").Concat(Process.GetProcessesByName("Awwab")))
        {
            if (p.Id == me) continue;
            try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
        }
    }

    private static void CreateShortcut(string path, string target)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            // WScript.Shell can only save under an ANSI name, and "أوّاب.lnk" isn't one on most PCs:
            // save under a plain name, then move it into place.
            var temp = Path.Combine(Path.GetTempPath(), $"awwab-{Guid.NewGuid():N}.lnk");
            dynamic link = shell.CreateShortcut(temp);
            link.TargetPath = target;
            link.WorkingDirectory = Path.GetDirectoryName(target);
            link.IconLocation = target + ",0";
            link.Description = "Awwab - prayer times and adhan";
            link.Save();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception) { }
    }
}
