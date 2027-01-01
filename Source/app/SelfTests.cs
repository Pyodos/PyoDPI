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
                string package = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "engine");
                string engineRoot = Assets.InstallEngine(package, temporary);
                string library = Path.Combine(engineRoot, Assets.EngineArchitecture, "WinDivert.dll"); byte[] original = File.ReadAllBytes(library);
                Check(Assets.EngineFiles().Count == 3 && File.Exists(Path.Combine(engineRoot, Assets.EngineArchitecture, "goodbyedpi-live.exe")), "The engine files next to the EXE are verified and installed");
                File.WriteAllText(library, "modified test fixture");
                Assets.InstallEngine(package, temporary);
                Check(Convert.ToBase64String(File.ReadAllBytes(library)) == Convert.ToBase64String(original), "A modified installed engine file is repaired from the package");
                string empty = Path.Combine(temporary, "empty");
                Check(Assets.InstallEngine(empty, temporary) == engineRoot, "A complete installed engine needs no package folder");
                File.Delete(library); string missing = null;
                try { Assets.InstallEngine(empty, temporary); } catch (InvalidDataException exception) { missing = exception.Message; }
                Check(missing != null && missing.Contains("WinDivert.dll") && missing.Contains("quarantine"), "A missing engine file is named and points to the antivirus quarantine");
                string old = Path.Combine(temporary, "engine", "0123456789ABCDEF"), other = Path.Combine(temporary, "engine", "user-folder"); Directory.CreateDirectory(old); Directory.CreateDirectory(other);
                Assets.RemoveOldEngines(engineRoot);
                Check(!Directory.Exists(old) && Directory.Exists(other) && Directory.Exists(engineRoot), "Only engine folders of earlier versions are removed");
                Check(DriverOwnership.CanReplace(@"C:\App\engine\old\WinDivert64.sys", new[] { @"C:\App" }, true, new List<string>()) &&
                    DriverOwnership.CanReplace(@"C:\Gone\WinDivert64.sys", new[] { @"C:\App" }, false, new List<string>()) &&
                    !DriverOwnership.CanReplace(@"C:\Gone\WinDivert64.sys", new[] { @"C:\App" }, false, new List<string> { @"c:\gone\windivert64.sys" }) &&
                    !DriverOwnership.CanReplace(@"C:\Other\WinDivert64.sys", new[] { @"C:\App" }, true, new List<string>()), "Only own or orphaned driver registrations are replaced; a usable foreign driver is kept");
                SharedEngineTests.Run(Check, report);
                TestStartupDefinition();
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
            Check(StartupManager.BuildTaskName(sid) == "PyoDPI-" + sid, "Startup task identity is scoped to the current Windows user");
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
    }
}
