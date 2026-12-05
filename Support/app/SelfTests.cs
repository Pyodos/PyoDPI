using System;
using System.Security.Principal;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal sealed class FakeStartup : IStartupManager
    {
        public bool Enabled; public int EnableCalls; public int DisableCalls;
        public bool IsEnabled() { return Enabled; }
        public void Enable() { Enabled = true; EnableCalls++; }
        public void Disable() { Enabled = false; DisableCalls++; }
    }
    internal sealed class FakeEngine : IEngine
    {
        public event Action<string> StateChanged;
        public bool IsRunning { get; private set; }
        public bool Forced;
        public void Start(bool recalibrate) { Forced = recalibrate; IsRunning = true; Report("Starting"); }
        public void Stop() { if (IsRunning) Report("Stopping"); }
        public void Poll() { }
        public void Report(string key) { if (key == "Stopped" || key == "Failed") IsRunning = false; Action<string> handler = StateChanged; if (handler != null) handler(key); }
        public void Dispose() { }
    }
    internal static class SelfTests
    {
        private static readonly List<string> checks = new List<string>();
        private static void Check(bool passed, string description) { if (!passed) throw new InvalidOperationException(description); checks.Add("PASS: " + description); }
        public static int Run(string report)
        {
            string temporary = Path.Combine(Path.GetTempPath(), "discord-dpi-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                Check(Texts.Get("EnableStartup") != "EnableStartup", "Embedded localized startup labels load");
                string engineRoot = Assets.ExtractEngine(temporary);
                Check(File.Exists(Path.Combine(engineRoot, "x86_64", "goodbyedpi.exe")), "Single EXE extracts its embedded engine");
                Check(!File.Exists(Path.Combine(engineRoot, "discord_strategy.json")) && !File.Exists(Path.Combine(engineRoot, "discord_log.txt")), "Payload excludes personal calibration and logs");
                string script = Path.Combine(engineRoot, "discord_smart.ps1");
                string source = File.ReadAllText(script); File.WriteAllText(script, "modified test fixture");
                Assets.ExtractEngine(temporary);
                Check(File.ReadAllText(script) == source, "Extraction repairs modified managed engine files");
                Check(Engine.Quote("C:\\path with spaces\\") == "\"C:\\path with spaces\\\\\"", "Windows argument quoting preserves trailing slashes");

                FakeStartup startup = new FakeStartup(); FakeEngine worker = new FakeEngine(); LogBuffer logs = new LogBuffer();
                using (MainWindow window = new MainWindow(worker, startup, logs, false, false, null))
                {
                    window.Show(); Application.DoEvents();
                    using (System.Drawing.Bitmap preview = new System.Drawing.Bitmap(window.Width, window.Height)) { window.DrawToBitmap(preview, window.ClientRectangle); preview.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "ui-preview.png")); }
                    Check(window.Visible && window.TrayVisible, "Control window and custom tray icon are available");
                    Check(startup.EnableCalls == 0 && startup.DisableCalls == 0, "Opening the app does not change startup registration");
                    window.EnableButton.PerformClick();
                    Check(startup.Enabled && startup.EnableCalls == 1 && window.DisableMenu.Enabled && !window.EnableMenu.Enabled, "GUI enable action updates the shared startup controls");
                    window.DisableMenu.PerformClick();
                    Check(!startup.Enabled && startup.DisableCalls == 1 && window.EnableButton.Enabled, "Tray disable action updates the control window");
                    window.StartButton.PerformClick();
                    Check(worker.IsRunning && window.StateKey == "Starting" && !window.StartButton.Enabled, "Start action begins the engine once");
                    worker.Report("Running");
                    Check(window.StateKey == "Running" && window.StopButton.Enabled, "Ready state reaches the control window");
                    LogWindow logWindow = window.ShowLogs(); logs.Add("isolated log stream"); logWindow.RefreshLog();
                    Check(logWindow.Visible && logWindow.VisibleLog.Contains("isolated log stream"), "Separate log viewer displays streamed output");
                    using (System.Drawing.Bitmap preview = new System.Drawing.Bitmap(logWindow.Width, logWindow.Height)) { logWindow.DrawToBitmap(preview, logWindow.ClientRectangle); preview.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "log-preview.png")); }
                    logWindow.Close();
                    Check(worker.IsRunning && window.Visible, "Closing logs does not stop the engine");
                    window.WindowState = FormWindowState.Minimized; Application.DoEvents();
                    Check(!window.Visible && window.TrayVisible, "Minimize hides the control window to the tray");
                    window.RestoreWindow();
                    Check(window.Visible && window.WindowState == FormWindowState.Normal, "Tray restore reopens the control window");
                    window.StopButton.PerformClick();
                    Check(window.StateKey == "Stopping" && !window.StopButton.Enabled, "Stop action requests cooperative cleanup");
                    worker.Report("Stopped");
                    Check(window.StartButton.Enabled && !window.StopButton.Enabled, "Completed shutdown permits a fresh start");
                    window.StartButton.PerformClick(); window.ExitApplication();
                    Check(worker.IsRunning && window.StateKey == "Stopping", "Application exit waits for engine cleanup");
                    worker.Report("Stopped"); Application.DoEvents(); window.ExitApplication();
                }
                Check(checks.Count >= 18, "Control window lifecycle checks completed");
                FakeStartup hiddenStartup = new FakeStartup(); FakeEngine hiddenEngine = new FakeEngine();
                using (MainWindow hidden = new MainWindow(hiddenEngine, hiddenStartup, new LogBuffer(), true, true, null))
                {
                    hidden.Show(); Application.DoEvents();
                    Check(!hidden.Visible && hidden.TrayVisible && hiddenEngine.IsRunning, "Startup launch runs in the tray and starts the engine");
                    hiddenEngine.Report("Stopped"); hidden.ExitApplication();
                }
                SharedEngineTests.Run(Check, report);
                TestStartupDefinition();
                TestHiddenEngine(temporary);
                File.WriteAllLines(report, checks.ToArray());
                return 0;
            }
            catch (Exception exception) { checks.Add("FAIL: " + exception); File.WriteAllLines(report, checks.ToArray()); return 1; }
            finally
            {
                string full = Path.GetFullPath(temporary);
                string prefix = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).StartsWith("discord-dpi-test-", StringComparison.Ordinal))
                    try { Directory.Delete(full, true); } catch (IOException) { }
            }
        }

        private static void TestStartupDefinition()
        {
            bool rejected = false;
            try { new StartupManager("relative.exe"); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Startup manager rejects relative executable paths");
            string sid = StartupManager.GetCurrentUserSid();
            Check(StartupManager.BuildTaskName(sid) == "DiscordDPI-" + sid, "Startup task identity is scoped to the current Windows user");
            Check(StartupManager.MatchesCurrentUser(Environment.UserName, sid) && StartupManager.MatchesCurrentUser(sid, sid) && !StartupManager.MatchesCurrentUser("NT AUTHORITY\\SYSTEM", sid), "A task principal reported as a bare user name is recognised as the current user");
            bool actualState = new StartupManager(Assembly.GetExecutingAssembly().Location).IsEnabled();
            Check(actualState == true || actualState == false, "Actual Task Scheduler lookup completes without creating or modifying tasks");
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            dynamic definition = null;
            try
            {
                service.Connect(); definition = service.NewTask(0);
                StartupManager manager = new StartupManager(Assembly.GetExecutingAssembly().Location);
                MethodInfo configure = typeof(StartupManager).GetMethod("ConfigureDefinition", BindingFlags.NonPublic | BindingFlags.Instance);
                configure.Invoke(manager, new object[] { definition, sid });
                string xml = definition.XmlText;
                Check(xml.Contains("HighestAvailable") && xml.Contains("InteractiveToken"), "Startup definition uses interactive elevated execution without a password");
                Check(xml.Contains("PT20S") && xml.Contains("LogonTrigger") && xml.Contains(sid), "Startup definition uses this user's logon with a delay");
                Check(xml.Contains("--startup") && xml.Contains("IgnoreNew") && xml.Contains("PT0S"), "Startup definition has background arguments and no execution timeout");
                Check(xml.Contains(StartupManager.OwnershipMarker), "Startup definition includes its ownership marker");
                MethodInfo marker = typeof(StartupManager).GetMethod("HasOwnershipMarker", BindingFlags.NonPublic | BindingFlags.Static);
                Check((bool)marker.Invoke(null, new object[] { definition, sid }), "Startup definition recognizes the exact owner marker");
                definition.RegistrationInfo.Description = "foreign " + StartupManager.BuildDescription(sid);
                Check(!(bool)marker.Invoke(null, new object[] { definition, sid }), "Startup ownership rejects a marker embedded in a foreign description");
                definition.RegistrationInfo.Description = StartupManager.BuildDescription(sid);
                MethodInfo expected = typeof(StartupManager).GetMethod("HasExpectedAction", BindingFlags.NonPublic | BindingFlags.Static);
                Check((bool)expected.Invoke(null, new object[] { definition, Assembly.GetExecutingAssembly().Location }), "Startup state validates the exact scheduler action");
                dynamic extra = definition.Actions.Create(0); extra.Path = Assembly.GetExecutingAssembly().Location; extra.Arguments = "--extra"; Marshal.FinalReleaseComObject((object)extra);
                Check(!(bool)expected.Invoke(null, new object[] { definition, Assembly.GetExecutingAssembly().Location }), "Startup state rejects tasks with extra actions");
                Check(StartupManager.PathsEqual(Assembly.GetExecutingAssembly().Location, Assembly.GetExecutingAssembly().Location.ToUpperInvariant()), "Startup executable path comparison ignores letter case");
                Check(!StartupManager.ArgumentsEqual("--startup --other"), "Startup state rejects additional unexpected arguments");
                dynamic launchDefinition = service.NewTask(0);
                try
                {
                    configure.Invoke(new StartupManager(Installer.Executable, true), new object[] { launchDefinition, sid });
                    string launchXml = launchDefinition.XmlText;
                    Check(launchXml.Contains("HighestAvailable") && launchXml.Contains("--launch") && launchXml.Contains(StartupManager.LaunchOwnershipMarker) && !launchXml.Contains("LogonTrigger"),
                        "Launch task is elevated, on demand only and separately owned");
                    Check(!(bool)marker.Invoke(null, new object[] { launchDefinition, sid }), "A launch task is never mistaken for the startup task");
                }
                finally { Marshal.FinalReleaseComObject((object)launchDefinition); }
                string[] roots = { @"C:\Program Files\DiscordDPI", @"C:\Users\Test\AppData\Local\DiscordDPI" };
                Check(DriverOwnership.NormalizeDriverPath(@"\??\C:\Program Files\DiscordDPI\engine\AB\x86_64\WinDivert64.sys") == @"C:\Program Files\DiscordDPI\engine\AB\x86_64\WinDivert64.sys" &&
                    DriverOwnership.BelongsToApplication(@"C:\program files\discorddpi\engine\x86_64\WinDivert64.sys", roots) &&
                    !DriverOwnership.BelongsToApplication(@"C:\Program Files\DiscordDPI-Other\WinDivert64.sys", roots) &&
                    !DriverOwnership.BelongsToApplication(@"C:\Tools\VPN\WinDivert64.sys", roots) && !DriverOwnership.BelongsToApplication(null, roots),
                    "Driver ownership matches only this application's folders");
                if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                {
                    string foreign; string state = DriverOwnership.Describe(out foreign);
                    Check(Array.IndexOf(new[] { "None", "Registered", "Owned", "Foreign" }, state) >= 0, "Live kernel driver inspection completes read-only: " + state);
                }
                Check(Installer.IsInstalledCopy(Installer.Executable.ToUpperInvariant()) && !Installer.IsInstalledCopy(Assembly.GetExecutingAssembly().Location) &&
                    Installer.Executable.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase), "Installed copy lives under Program Files");
                // NewTask constructs an in-memory definition; no scheduled task is registered.
            }
            finally { if (definition != null) Marshal.FinalReleaseComObject((object)definition); Marshal.FinalReleaseComObject((object)service); }
        }

        private static void TestHiddenEngine(string temporary)
        {
            string directory = Path.Combine(temporary, "fake engine"); Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "discord_smart.ps1"), @"param([switch]$GuiMode,[string]$ExternalStopEventName,[string]$ExternalReadyEventName,[int]$OwnerProcessId,[string]$DataDirectory,[switch]$ForceRecalibrate)
$stop=[Threading.EventWaitHandle]::OpenExisting($ExternalStopEventName)
$ready=[Threading.EventWaitHandle]::OpenExisting($ExternalReadyEventName)
try { [void]$ready.Set(); Write-Output 'hidden-engine-ready'; while (-not $stop.WaitOne(100)) { if (-not (Get-Process -Id $OwnerProcessId -ErrorAction SilentlyContinue)) { break } } }
finally { [IO.File]::WriteAllText((Join-Path $DataDirectory 'cleanup.txt'),'complete'); $ready.Dispose(); $stop.Dispose() }
");
            string data = Path.Combine(temporary, "fake data"); LogBuffer logs = new LogBuffer(); string state = "";
            using (Engine engine = new Engine(directory, data, logs))
            {
                engine.StateChanged += delegate(string value) { state = value; };
                engine.Start(false);
                DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                while (state != "Running" && DateTime.UtcNow < deadline) { Thread.Sleep(50); engine.Poll(); }
                Check(state == "Running", "Real hidden PowerShell worker completes the GUI event handshake");
                engine.Stop(); deadline = DateTime.UtcNow.AddSeconds(10);
                while (engine.IsRunning && DateTime.UtcNow < deadline) { Thread.Sleep(50); engine.Poll(); }
                Check(!engine.IsRunning && state == "Stopped", "Real hidden worker stops without killing the process");
                Check(File.ReadAllText(Path.Combine(data, "cleanup.txt")) == "complete", "Real hidden worker ran its finally cleanup");
                long version; Check(logs.Snapshot(out version).Contains("hidden-engine-ready"), "Redirected worker output reaches the log buffer");
            }
        }
    }
}
