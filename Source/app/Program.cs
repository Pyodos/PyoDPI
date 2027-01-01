using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("PyoDPI")]
[assembly: AssemblyProduct("PyoDPI")]
[assembly: AssemblyDescription("PyoDPI - Discord, Roblox and web DPI helper")]
[assembly: AssemblyCompany("Pyodos")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Pyodos. GPL-3.0. https://github.com/Pyodos/PyoDPI")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace DiscordDpiApp
{
    internal static class Program
    {
        /// <summary>Set by the window (language change) to start the app again after it has fully exited.</summary>
        internal static bool RestartRequested;

        [STAThread]
        private static int Main(string[] arguments)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
            if (arguments.Length > 0 && arguments[0] == "--self-test") { Texts.Language = "en"; return SelfTests.Run(arguments.Length > 1 ? arguments[1] : Path.Combine(Path.GetTempPath(), "pyodpi-self-test.txt")); }
            if (arguments.Length > 1 && arguments[0] == "--shared-live-test") return SharedLiveTests.Run(arguments[1]);
            bool startupLaunch = Array.IndexOf(arguments, "--startup") >= 0;
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                string self = Assembly.GetExecutingAssembly().Location;
                string package = Path.Combine(Path.GetDirectoryName(self), "engine");
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                {
                    // The user's "open without UAC prompt" setting is the launch task itself; it only starts the protected installed copy.
                    if (!startupLaunch && Installer.MatchesInstalled(self) && new StartupManager(Installer.Executable, true).TryRun()) return 0;
                    try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, startupLaunch ? "--startup" : "") { UseShellExecute = true, Verb = "runas" }); }
                    catch (Win32Exception) { MessageBox.Show(Texts.Get("NoAdmin"), Texts.Get("Title"), MessageBoxButtons.OK, MessageBoxIcon.Information); return 1; }
                    return 0;
                }
                if (!Installer.IsInstalledCopy(self))
                {
                    bool installed;
                    try { Assets.InstallEngine(package, Installer.Directory); installed = Installer.Install(self); }
                    catch (InvalidDataException) { throw; } // Engine files are missing next to the EXE: an older installed copy must not start silently.
                    catch (Exception) { installed = false; }
                    if (installed || File.Exists(Installer.Executable))
                    {
                        Process.Start(new ProcessStartInfo(Installer.Executable, startupLaunch ? "--startup" : "") { UseShellExecute = false, WorkingDirectory = Installer.Directory });
                        return 0;
                    }
                }
                string suffix = identity.User.Value;
                bool first;
                using (Mutex mutex = new Mutex(true, "Local\\DiscordDpiApp-" + suffix, out first))
                {
                    if (!first)
                    {
                        EventWaitHandle existing;
                        if (EventWaitHandle.TryOpenExisting("Local\\DiscordDpiShow-" + suffix, out existing)) using (existing) existing.Set();
                        return 0;
                    }
                    try
                    {
                        using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DiscordDpiShow-" + suffix))
                        {
                            if (Installer.IsInstalledCopy(self)) MigrateFromDiscordDpi();
                            string engineDirectory = Assets.InstallEngine(package, Installer.IsInstalledCopy(self) ? Installer.Directory : Assets.DataRoot);
                            Assets.RemoveOldEngines(engineDirectory);
                            string data = Path.Combine(Assets.DataRoot, "data"); Directory.CreateDirectory(data);
                            string oldStrategy = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lib", "discord_strategy.json");
                            if (!File.Exists(oldStrategy)) oldStrategy = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Support", "lib", "discord_strategy.json");
                            string newStrategy = Path.Combine(data, "discord_strategy.json");
                            if (!File.Exists(oldStrategy)) oldStrategy = Path.Combine(Assets.LegacyDataRoot, "data", "discord_strategy.json");
                            if (!File.Exists(newStrategy) && File.Exists(oldStrategy)) File.Copy(oldStrategy, newStrategy, false);
                            string hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
                            using (SharedEngineManager engine = new SharedEngineManager(new NativeRuntimeBackend(engineDirectory, data), true, new ServiceDns(hostsPath), data))
                            using (ServicesWindow window = new ServicesWindow(engine, new StartupManager(self), true, startupLaunch, show, Installer.IsInstalledCopy(self) ? new StartupManager(self, true) : null, true)) Application.Run(window);
                        }
                    }
                    finally { mutex.ReleaseMutex(); }
                }
                // The single-instance mutex is released here, so the new process becomes the first instance.
                if (RestartRequested) Process.Start(new ProcessStartInfo(self) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(self) });
                return 0;
            }
            catch (Exception exception)
            {
                MessageBox.Show(exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); return 1;
            }
        }

        /// <summary>
        /// One-time move from the DiscordDPI install: scheduled tasks are re-created under the PyoDPI
        /// names and the old Program Files copy is removed. Best effort; leftovers are retried next start.
        /// </summary>
        private static void MigrateFromDiscordDpi()
        {
            StartupManager.MigrateLegacyTasks(Installer.Executable);
            if (!Directory.Exists(Installer.LegacyDirectory)) return;
            try { Directory.Delete(Installer.LegacyDirectory, true); }
            catch (IOException) { } // A loaded driver file stays until Windows releases it.
            catch (UnauthorizedAccessException) { }
        }
    }
}
