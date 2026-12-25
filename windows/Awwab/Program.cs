using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using Awwab.Services;

namespace Awwab;

public static class Program
{
    /// Double-clicking the downloaded exe installs it and starts the installed copy;
    /// later runs (and Windows startup) go straight to the app.
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--uninstall"))
        {
            new Application();
            Installer.Uninstall(quiet: args.Contains("--quiet"));
            return 0;
        }

        // `--demo <state>` shows one window and nothing else, for screenshots; it installs nothing.
        int demo = Array.IndexOf(args, "--demo");
        if (demo >= 0 && demo + 1 < args.Length)
        {
            var demoApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            demoApp.Startup += (_, _) => new AppController(justInstalled: false).Demo(args[demo + 1]);
            return demoApp.Run();
        }

        if (!Installer.IsInstalledCopy && Installer.Install())
        {
            Process.Start(new ProcessStartInfo(Installer.InstalledExe, "--installed") { UseShellExecute = true });
            return 0;
        }

        using var mutex = new Mutex(true, "Awwab.SingleInstance", out bool first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Awwab.ShowPanel");
        if (!first)
        {
            // Already running (it starts with Windows): opening it again just shows the panel.
            if (!args.Contains("--background")) showSignal.Set();
            return 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var controller = new AppController(justInstalled: args.Contains("--installed"));
        app.Startup += (_, _) =>
        {
            controller.Start();
            var listener = new Thread(() =>
            {
                while (showSignal.WaitOne())
                    app.Dispatcher.BeginInvoke(controller.ShowFromOutside);
            }) { IsBackground = true };
            listener.Start();
        };
        return app.Run();
    }
}
