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
            if (arguments.Length > 0 && arguments[0] == "--self-test") return SelfTests.Run(arguments.Length > 1 ? arguments[1] : Path.Combine(Path.GetTempPath(), "discord-dpi-self-test.txt"));
            bool startupLaunch = Array.IndexOf(arguments, "--startup") >= 0;
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                {
                    try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, startupLaunch ? "--startup" : "") { UseShellExecute = true, Verb = "runas" }); }
                    catch (Win32Exception) { MessageBox.Show(Texts.Get("NoAdmin"), Texts.Get("Title"), MessageBoxButtons.OK, MessageBoxIcon.Information); return 1; }
                    return 0;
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
                            string engineDirectory = Assets.ExtractEngine(Assets.DataRoot);
                            string data = Path.Combine(Assets.DataRoot, "data"); Directory.CreateDirectory(data);
                            string oldStrategy = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lib", "discord_strategy.json");
                            string newStrategy = Path.Combine(data, "discord_strategy.json");
                            if (!File.Exists(newStrategy) && File.Exists(oldStrategy)) File.Copy(oldStrategy, newStrategy, false);
                            LogBuffer buffer = new LogBuffer();
                            using (Engine engine = new Engine(engineDirectory, data, buffer))
                            using (MainWindow window = new MainWindow(engine, new StartupManager(Assembly.GetExecutingAssembly().Location), buffer, true, startupLaunch, show)) Application.Run(window);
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
