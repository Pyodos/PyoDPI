using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;

namespace DiscordDpiApp
{
    internal static class SharedLiveTests
    {
        private static void Await(SharedEngineManager manager, Func<bool> completed)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(35);
            do { manager.Poll(); if (completed()) return; Thread.Sleep(30); } while (DateTime.UtcNow < deadline);
            throw new TimeoutException("The live engine did not acknowledge the expected state.");
        }
        public static int Run(string report)
        {
            List<string> checks = new List<string>();
            string temporary = Path.Combine(Path.GetTempPath(), "connection-hub-live-" + Guid.NewGuid().ToString("N"));
            SharedEngineManager manager = null;
            try
            {
                if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new UnauthorizedAccessException("The live WinDivert test requires Windows administrator elevation.");
                DriverOwnership.CleanupPreviousLiveTest();
                string engine = Assets.InstallEngine(Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "engine"), temporary);
                NativeRuntimeBackend backend = new NativeRuntimeBackend(engine, Path.Combine(temporary, "data"));
                manager = new SharedEngineManager(backend, false);
                manager.Discord.Start(false); Await(manager, delegate { return manager.Discord.StateKey == "Running"; });
                int pid = manager.ProcessId;
                checks.Add("PASS: Real WinDivert engine activated, PID " + pid);
                using (Process worker = Process.GetProcessById(pid))
                    if (worker.MainWindowHandle != IntPtr.Zero) throw new InvalidOperationException("The worker unexpectedly opened a window.");
                checks.Add("PASS: Packet worker has no visible window");
                manager.Roblox.Start(false); Await(manager, delegate { return manager.Roblox.StateKey == "Running"; });
                if (manager.ProcessId != pid || !manager.Discord.IsRunning) throw new InvalidOperationException("Attaching Roblox interrupted Discord or restarted the worker.");
                checks.Add("PASS: Roblox attached while Discord stayed active, same PID " + pid);
                manager.Discord.Stop(); Await(manager, delegate { return manager.Discord.StateKey == "Stopped"; });
                if (manager.ProcessId != pid || manager.Roblox.StateKey != "Running") throw new InvalidOperationException("Discord stop affected Roblox.");
                checks.Add("PASS: Discord detached while Roblox stayed active, same PID " + pid);
                manager.Discord.Start(false); Await(manager, delegate { return manager.Discord.StateKey == "Running"; });
                if (manager.ProcessId != pid) throw new InvalidOperationException("Discord reconnect restarted the worker.");
                checks.Add("PASS: Discord reattached without restarting the packet worker");
                manager.GeneralWeb.Start(false); Await(manager, delegate { return manager.GeneralWeb.StateKey == "Running"; });
                if (manager.ProcessId != pid || !manager.GeneralCoverage || !manager.Discord.Desired || !manager.Roblox.Desired) throw new InvalidOperationException("General Web changed the worker or selected services.");
                checks.Add("PASS: General Web attached without restarting, same PID " + pid);
                manager.GeneralWeb.Start(true);
                Await(manager, delegate { return manager.GeneralWeb.StateKey == "Running" || manager.GeneralWeb.StateKey == "Degraded"; });
                if (manager.GeneralWeb.StateKey != "Running") throw new InvalidOperationException("The real General Web DNS/HTTPS checks failed.");
                checks.Add("PASS: A UDP DNS query to a documentation-only address was answered through HTTPS");
                checks.Add("PASS: General Web reached example.com, wikipedia.org and microsoft.com over HTTPS");
                manager.GeneralWeb.Stop(); Await(manager, delegate { return manager.GeneralWeb.StateKey == "Stopped"; });
                if (manager.ProcessId != pid || manager.GeneralCoverage || !manager.Discord.IsRunning || !manager.Roblox.IsRunning) throw new InvalidOperationException("Leaving General Web lost the selected service state.");
                checks.Add("PASS: General Web stopped and selected coverage returned in the same worker");
                manager.Roblox.Stop(); Await(manager, delegate { return manager.Roblox.StateKey == "Stopped"; });
                manager.Discord.Stop(); Await(manager, delegate { return manager.Discord.StateKey == "Stopped"; });
                if (!manager.IsRunning || manager.ProcessId != pid) throw new InvalidOperationException("An empty service selection stopped the shared worker.");
                checks.Add("PASS: Empty policy keeps the shared worker idle in the same process");
                manager.Discord.Start(false); Await(manager, delegate { return manager.Discord.StateKey == "Running"; });
                manager.StopEngine(); Await(manager, delegate { return !manager.IsRunning && manager.Discord.StateKey == "Stopped"; });
                manager.Discord.Start(false); Await(manager, delegate { return manager.Discord.StateKey == "Running"; });
                int restarted = manager.ProcessId;
                for (DateTime settle = DateTime.UtcNow.AddSeconds(3); DateTime.UtcNow < settle; Thread.Sleep(50)) manager.Poll();
                if (!manager.IsRunning || manager.ProcessId != restarted || manager.Discord.StateKey != "Running") throw new InvalidOperationException("The worker started after closing the driver did not stay running.");
                checks.Add("PASS: After closing the driver, Discord restarts on a new worker that stays running, PID " + restarted);
                manager.Probe = delegate { return backend.Strategy == 1; };
                string saved = Path.Combine(temporary, "data", "discord_strategy.json");
                manager.Discord.Start(true); Await(manager, delegate { return backend.Strategy == 1 && manager.Discord.StateKey == "Running"; });
                manager.Discord.Start(true); Await(manager, delegate { return File.Exists(saved); }); // Automatic checks are off here, so confirm the new setting by hand.
                if (!manager.IsRunning || manager.ProcessId == restarted || manager.Discord.StateKey != "Running") throw new InvalidOperationException("The search did not move the real engine to the working setting.");
                checks.Add("PASS: When checks fail, the real engine restarts with the next setting and saves it, PID " + manager.ProcessId);
                manager.Stop(); Await(manager, delegate { return !manager.IsRunning; });
                checks.Add("PASS: Owned worker completed cooperative shutdown");
                if (DriverOwnership.ImagePath("WinDivert") != null || DriverOwnership.ImagePath("WinDivert14") != null) throw new InvalidOperationException("An owned driver registration remained after shutdown.");
                checks.Add("PASS: Owned driver service was stopped and its registration removed");
                manager.Dispose(); manager = null;
                checks.Add("NOTE: This test changed no hosts entries or startup tasks and did not log into Discord or Roblox.");
                File.WriteAllLines(report, checks.ToArray()); return 0;
            }
            catch (Exception exception)
            {
                checks.Add("FAIL: " + exception);
                if (manager != null) foreach (ServiceSession service in manager.Services) { long version; checks.Add(service.Definition.Id + " logs:\n" + service.Logs.Snapshot(out version)); }
                File.WriteAllLines(report, checks.ToArray()); return 1;
            }
            finally
            {
                if (manager != null)
                    try { manager.Dispose(); } catch (Exception cleanup) { File.AppendAllText(report, "\nFAIL: Final cleanup: " + cleanup.Message); }
                string full = Path.GetFullPath(temporary);
                if (full.StartsWith(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full).StartsWith("connection-hub-live-", StringComparison.Ordinal))
                    try { if (Directory.Exists(full)) Directory.Delete(full, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
