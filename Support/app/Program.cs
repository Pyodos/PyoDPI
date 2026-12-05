using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Discord DPI")]
[assembly: AssemblyProduct("Discord DPI")]
[assembly: AssemblyDescription("Discord DPI desktop controller")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace DiscordDpiApp
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] arguments)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
            if (arguments.Length > 0 && arguments[0] == "--self-test") return SelfTests.Run(arguments.Length > 1 ? arguments[1] : Path.Combine(Path.GetTempPath(), "discord-dpi-self-test.txt"));
            if (arguments.Length > 1 && arguments[0] == "--shared-live-test") return SharedLiveTests.Run(arguments[1]);
            bool startupLaunch = Array.IndexOf(arguments, "--startup") >= 0;
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                string self = Assembly.GetExecutingAssembly().Location;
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
                    try { installed = Installer.Install(self); }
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
                            string engineDirectory = Assets.ExtractEngine(Installer.IsInstalledCopy(self) ? Installer.Directory : Assets.DataRoot);
                            string data = Path.Combine(Assets.DataRoot, "data"); Directory.CreateDirectory(data);
                            string oldStrategy = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lib", "discord_strategy.json");
                            if (!File.Exists(oldStrategy)) oldStrategy = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Support", "lib", "discord_strategy.json");
                            string newStrategy = Path.Combine(data, "discord_strategy.json");
                            if (!File.Exists(newStrategy) && File.Exists(oldStrategy)) File.Copy(oldStrategy, newStrategy, false);
                            string hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
                            using (SharedEngineManager engine = new SharedEngineManager(new NativeRuntimeBackend(engineDirectory, data), true, new ServiceDns(hostsPath), data))
                            using (ServicesWindow window = new ServicesWindow(engine, new StartupManager(self), true, startupLaunch, show, Installer.IsInstalledCopy(self) ? new StartupManager(self, true) : null, true)) Application.Run(window);
                        }
                    }
                    finally { mutex.ReleaseMutex(); }
                }
                return 0;
            }
            catch (Exception exception)
            {
                MessageBox.Show(exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); return 1;
            }
        }
    }
}
