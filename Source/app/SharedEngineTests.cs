using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal sealed class FakeRuntimeBackend : IRuntimeBackend
    {
        public event Action<string> Output;
        public bool IsRunning { get; private set; }
        public int ProcessId { get { return IsRunning ? 4321 : 0; } }
        public long AcknowledgedRevision { get; private set; }
        public long LastRevision;
        public string[] LastDomains;
        public int Starts;
        public bool Crash;
        public bool General;
        public void Apply(long revision, string[] domains, bool general) { if (!IsRunning) { IsRunning = true; Starts++; } LastRevision = revision; LastDomains = domains; General = general; }
        public void Acknowledge() { AcknowledgedRevision = LastRevision; }
        public void Emit(string value) { Action<string> handler = Output; if (handler != null) handler(value); }
        public void Poll() { if (Crash) { IsRunning = false; throw new InvalidOperationException("Test worker exited"); } }
        public void Stop() { IsRunning = false; }
        public void Dispose() { Stop(); }
    }
    internal static class SharedEngineTests
    {
        public static void Run(Action<bool, string> check, string report)
        {
            string saved = "{\"schema_version\":3,\"machine_binding\":\"test-machine\",\"best_strategy\":\"TTL5_Only\",\"best_args\":\"--set-ttl 5\"}";
            check(NativeRuntimeBackend.ChooseArguments(saved, "test-machine") == "--set-ttl 5", "A valid existing domain-scoped calibration is preserved");
            check(NativeRuntimeBackend.ChooseArguments(saved, "other-machine") == "-5 --set-ttl 5", "Calibration from another machine is rejected");
            check(NativeRuntimeBackend.ChooseArguments(saved.Replace("--set-ttl 5", "--set-ttl 5 --block-quic"), "test-machine") == "-5 --set-ttl 5", "Modified or globally acting saved arguments are rejected");
            string original = "# User entry\r\n127.0.0.1 local.example\r\n";
            string combined = ServiceDns.ReplaceBlock(ServiceDns.ReplaceBlock(original, "Discord", new[] { "1.1.1.1 discord.com" }), "Roblox", new[] { "2.2.2.2 roblox.com" });
            string removed = ServiceDns.ReplaceBlock(combined, "Discord", new string[0]);
            check(removed.StartsWith(original, StringComparison.Ordinal) && !removed.Contains("discord.com") && removed.Contains("roblox.com"), "DNS cleanup preserves user entries and the other service's block");
            check(SharedEngineManager.SameSiteRedirect("https://discord.com/api", "/app") && SharedEngineManager.SameSiteRedirect("https://www.roblox.com/", "https://web.roblox.com/home") &&
                !SharedEngineManager.SameSiteRedirect("https://discord.com/", "http://discord.com/") && !SharedEngineManager.SameSiteRedirect("https://discord.com/", "https://blocked.example.net/") &&
                !SharedEngineManager.SameSiteRedirect("https://discord.com/", "https://notdiscord.com/") && !SharedEngineManager.SameSiteRedirect("https://discord.com/", null), "Probe redirects count only when they stay on the same HTTPS site");
            check(ServiceDns.ReplaceBlock(removed, "Roblox", new string[0]) == original, "Removing both managed DNS blocks restores original hosts text");
            bool rejected = false;
            try { ServiceDns.ReplaceBlock(original + "# BEGIN Connection Hub Discord\r\n", "Discord", new string[0]); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "Malformed DNS ownership markers preserve existing hosts content");
            string legacy = original + "# BEGIN Discord Smart Bypass (managed)\r\n1.1.1.1 discord.com\r\n# END Discord Smart Bypass (managed)\r\n";
            check(ServiceDns.ReplaceBlock(legacy, "Discord", new string[0]) == original, "Recognized legacy Discord DNS entries migrate without leaving conflicting rules");
            rejected = false;
            try { ServiceDns.ReplaceBlock(legacy.Replace("discord.com", "user.example"), "Discord", new string[0]); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "Unrecognized user entries in a legacy block are preserved");
            string fixture = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "hosts-fixture.txt");
            File.WriteAllText(fixture, combined, new System.Text.UTF8Encoding(false));
            using (SharedEngineManager fixtureManager = new SharedEngineManager(new FakeRuntimeBackend(), false))
                new ServiceDns(fixture, false).Deactivate(fixtureManager.Discord);
            check(File.ReadAllText(fixture) == removed && File.ReadAllBytes(fixture)[0] != 0xEF, "Atomic file cleanup preserves UTF-8 content and avoids adding a BOM");
            File.Delete(fixture);
            FakeRuntimeBackend runtime = new FakeRuntimeBackend();
            using (SharedEngineManager manager = new SharedEngineManager(runtime, false))
            {
                manager.Discord.Start(false);
                check(manager.Discord.StateKey == "Starting", "A service waits for engine acknowledgement before reporting ready");
                runtime.Acknowledge(); manager.Poll();
                check(manager.Discord.StateKey == "Running" && manager.Roblox.StateKey == "Idle", "Discord starts without enabling Roblox");
                manager.Roblox.Start(false); runtime.Acknowledge(); manager.Poll();
                check(manager.Roblox.StateKey == "Running" && runtime.Starts == 1 && Array.IndexOf(runtime.LastDomains, "discord.com") >= 0 && Array.IndexOf(runtime.LastDomains, "roblox.com") >= 0, "Both services share one worker and a combined policy");
                manager.Discord.Stop();
                check(manager.Discord.StateKey == "Stopping" && manager.Roblox.StateKey == "Running", "Stopping one service leaves the other running");
                check(Array.IndexOf(runtime.LastDomains, "discord.com") < 0 && Array.IndexOf(runtime.LastDomains, "roblox.com") >= 0, "A stopped service is actually removed from the published policy");
                runtime.Acknowledge(); manager.Poll();
                check(manager.Discord.StateKey == "Stopped" && manager.IsRunning && runtime.Starts == 1, "Detaching a service preserves the worker process");
                manager.Discord.Start(false); runtime.Acknowledge(); manager.Poll();
                manager.Discord.Start(false);
                check(runtime.Starts == 1 && manager.Discord.StateKey == "Running", "Reconnect and repeated start never duplicate the worker");
                manager.Discord.Log("discord-only-message"); manager.Roblox.Log("roblox-only-message");
                long version;
                check(!manager.Discord.Logs.Snapshot(out version).Contains("roblox-only-message") && !manager.Roblox.Logs.Snapshot(out version).Contains("discord-only-message"), "Service logs remain isolated");
                Texts.Language = "tr";
                using (ServicesWindow english = new ServicesWindow(manager, new FakeStartup(), false, false, null))
                {
                    english.Show(); Application.DoEvents();
                    string folder = Path.GetDirectoryName(Path.GetFullPath(report));
                    foreach (int page in new[] { 0, 2 })
                    {
                        english.Tabs.SelectedIndex = page; english.Update(); Application.DoEvents();
                        using (System.Drawing.Bitmap capture = new System.Drawing.Bitmap(english.Width, english.Height))
                        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(capture))
                        { graphics.CopyFromScreen(english.Location, System.Drawing.Point.Empty, english.Size); capture.Save(Path.Combine(folder, page == 0 ? "board-start-turkish.png" : "board-settings-turkish.png")); }
                    }
                    check(Texts.Get("StartHeading") == "Servisler", "Turkish labels load for the whole board");
                }
                Texts.Language = "en";
                check(Texts.Get("StartHeading") == "Services", "Switching back reloads the English labels");
                using (ServicesWindow window = new ServicesWindow(manager, new FakeStartup(), false, false, null))
                {
                    window.Text += " - UI preview";
                    window.Show(); Application.DoEvents();
                    check(window.Tabs.TabCount == 3 && window.DiscordPanel.Card.Visible && window.RobloxPanel.Card.Visible && window.GeneralPanel.Card.Visible, "All three service cards remain visible above their detail tabs");
                    window.DarkTheme.Checked = true;
                    check(window.DiscordPanel.Card.BackColor == BoardColors.Surface(true) && window.RobloxPanel.StopButton.Visible && window.DiscordPanel.StopButton.Visible, "Dark theme updates cards without changing service controls");
                    string previews = Path.GetDirectoryName(Path.GetFullPath(report));
                    Action<string> shot = delegate(string name)
                    {
                        window.Update(); Application.DoEvents();
                        using (System.Drawing.Bitmap capture = new System.Drawing.Bitmap(window.Width, window.Height))
                        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(capture))
                        { graphics.CopyFromScreen(window.Location, System.Drawing.Point.Empty, window.Size); capture.Save(Path.Combine(previews, name)); }
                    };
                    shot("board-start-dark.png");
                    window.Tabs.SelectedIndex = 2; shot("board-settings-dark.png");
                    window.DarkTheme.Checked = false; window.Tabs.SelectedIndex = 0; shot("board-start-light.png");
                    window.Tabs.SelectedIndex = 2; shot("board-settings-light.png");
                    window.DarkTheme.Checked = true;
                    using (ClosePrompt prompt = new ClosePrompt(true))
                    {
                        prompt.StartPosition = FormStartPosition.Manual; prompt.Location = new System.Drawing.Point(window.Left + 240, window.Top + 200);
                        prompt.Show(window); prompt.Update(); Application.DoEvents();
                        using (System.Drawing.Bitmap capture = new System.Drawing.Bitmap(prompt.Width, prompt.Height))
                        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(capture))
                        { graphics.CopyFromScreen(prompt.Location, System.Drawing.Point.Empty, prompt.Size); capture.Save(Path.Combine(previews, "close-prompt.png")); }
                        check(prompt.AcceptButton != null && prompt.AcceptButton.DialogResult == DialogResult.No, "Close prompt defaults to keeping the app in the tray");
                    }
                    bool fakeLoaded = true;
                    using (ClosePrompt prompt = new ClosePrompt(true, delegate { return fakeLoaded ? "Owned" : "None"; }, delegate { fakeLoaded = false; return true; }))
                    {
                        prompt.StartPosition = FormStartPosition.Manual; prompt.Location = new System.Drawing.Point(window.Left + 240, window.Top + 200);
                        prompt.Show(window); Application.DoEvents();
                        bool startedGreen = prompt.StatusKey == "Running";
                        prompt.ExitButton.PerformClick(); prompt.Update(); Application.DoEvents();
                        bool turnedRed = prompt.StatusKey == "Failed" && prompt.DialogResult != DialogResult.Yes;
                        using (System.Drawing.Bitmap capture = new System.Drawing.Bitmap(prompt.Width, prompt.Height))
                        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(capture))
                        { graphics.CopyFromScreen(prompt.Location, System.Drawing.Point.Empty, prompt.Size); capture.Save(Path.Combine(previews, "close-prompt-exiting.png")); }
                        Stopwatch waited = Stopwatch.StartNew();
                        while (prompt.DialogResult != DialogResult.Yes && waited.ElapsedMilliseconds < 3000) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
                        check(startedGreen && turnedRed && prompt.DialogResult == DialogResult.Yes && waited.ElapsedMilliseconds >= 800, "Exit shows the driver closing green to red, then closes about one second later");
                    }
                    window.ShowConsole(1); Application.DoEvents(); window.RobloxPanel.RefreshLog();
                    check(window.Tabs.SelectedIndex == 1 && manager.Discord.IsRunning && manager.Roblox.IsRunning && window.RobloxPanel.VisibleLog.Contains("roblox-only-message"), "Switching tabs preserves both services and shows the selected log");
                    for (int line = 0; line < 80; line++) manager.Roblox.Log("console scroll preview line " + line + " with enough text to show how long lines wrap inside the console view");
                    window.RobloxPanel.RefreshLog(); shot("board-console-dark.png");
                    window.DarkTheme.Checked = false; shot("board-console-light.png"); window.DarkTheme.Checked = true;
                    using (System.Drawing.Bitmap preview = new System.Drawing.Bitmap(window.Width, window.Height)) { window.DrawToBitmap(preview, window.ClientRectangle); preview.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "services-preview.png")); }
                    window.Update(); Application.DoEvents();
                    using (System.Drawing.Bitmap preview = new System.Drawing.Bitmap(window.Width, window.Height))
                    using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(preview))
                    {
                        graphics.CopyFromScreen(window.Location, System.Drawing.Point.Empty, window.Size);
                        preview.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "services-desktop.png"));
                    }
                    window.Tabs.SelectedIndex = 0; Application.DoEvents(); window.RobloxPanel.StopButton.PerformClick(); runtime.Acknowledge(); manager.Poll();
                    check(manager.Discord.IsRunning && !manager.Roblox.IsRunning, "Roblox stop button preserves Discord");
                    window.WindowState = FormWindowState.Minimized; Application.DoEvents(); check(!window.Visible, "Service board minimizes to the tray");
                    window.RestoreWindow(); window.ExitApplication();
                }
            }
            runtime = new FakeRuntimeBackend();
            using (SharedEngineManager manager = new SharedEngineManager(runtime, false))
            {
                manager.Discord.Start(false); runtime.Acknowledge(); manager.Poll();
                runtime.Emit("engine-line-for-active");
                long seen; check(manager.Discord.Logs.Snapshot(out seen).Contains("engine-line-for-active") && !manager.GeneralWeb.Logs.Snapshot(out seen).Contains("engine-line-for-active"), "Engine output reaches only the services using the engine");
                manager.StopEngine(); manager.Poll();
                check(!runtime.IsRunning && manager.Discord.StateKey == "Stopped" && !manager.Discord.IsRunning, "Closing the driver stops the engine and leaves services stopped, not stuck");
                manager.Discord.Start(false); runtime.Acknowledge(); manager.Poll();
                check(runtime.IsRunning && runtime.Starts == 2 && manager.Discord.StateKey == "Running", "Services start again after the driver was closed");
                manager.StopEngine(); manager.Stop(); manager.Poll(); manager.Roblox.Start(false);
                check(!runtime.IsRunning && !manager.Roblox.Desired, "A final stop keeps the engine closed even after a pending driver close");
            }
            runtime = new FakeRuntimeBackend();
            using (SharedEngineManager manager = new SharedEngineManager(runtime, false))
            {
                manager.Discord.Start(false); runtime.Acknowledge(); manager.Poll();
                manager.GeneralWeb.Start(false); runtime.Acknowledge(); manager.Poll();
                check(runtime.General && manager.GeneralCoverage && manager.Discord.Desired && !manager.Roblox.Desired && runtime.Starts == 1, "General Web preserves individual selections in one worker");
                bool blocked = false;
                try { manager.Discord.Stop(); } catch (InvalidOperationException) { blocked = true; }
                check(blocked && manager.Discord.Desired, "An individual stop cannot falsely claim exclusion from General Web");
                blocked = false;
                try { manager.Roblox.Start(false); } catch (InvalidOperationException) { blocked = true; }
                check(blocked && !manager.Roblox.Desired, "General Web cannot silently change a saved individual selection");
                using (ServicesWindow window = new ServicesWindow(manager, new FakeStartup(), false, false, null))
                {
                    window.Show(); Application.DoEvents();
                    window.DiscordPanel.SetCovered(manager.GeneralCoverage); window.RobloxPanel.SetCovered(manager.GeneralCoverage);
                    check(!window.DiscordPanel.StopButton.Enabled && !window.RobloxPanel.StartButton.Enabled && window.GeneralPanel.StopButton.Enabled, "UI explains broad coverage and routes control through General Web");
                    window.Tabs.SelectedIndex = 0; window.GeneralPanel.RefreshLog(); window.Update(); Application.DoEvents();
                    using (System.Drawing.Bitmap preview = new System.Drawing.Bitmap(window.Width, window.Height))
                    using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(preview))
                    { graphics.CopyFromScreen(window.Location, System.Drawing.Point.Empty, window.Size); preview.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "general-web-preview.png")); }
                    window.GeneralPanel.StopButton.PerformClick(); runtime.Acknowledge(); manager.Poll();
                    check(!runtime.General && !manager.GeneralCoverage && manager.Discord.IsRunning && !manager.Roblox.IsRunning && runtime.Starts == 1, "Stopping General Web restores selected services without restarting");
                    manager.Discord.Stop(); runtime.Acknowledge(); manager.Poll();
                    manager.GeneralWeb.Start(false); runtime.Acknowledge(); manager.Poll();
                    check(runtime.General && runtime.LastDomains.Length == 0 && runtime.Starts == 1, "General Web can run without any selected service");
                    window.ExitApplication();
                }
            }
            runtime = new FakeRuntimeBackend();
            using (SharedEngineManager manager = new SharedEngineManager(runtime, false))
            {
                manager.Discord.Start(false); manager.Roblox.Start(false); manager.Discord.Stop(); runtime.Acknowledge(); manager.Poll();
                check(manager.Discord.StateKey == "Stopped" && manager.Roblox.StateKey == "Running", "Rapid pending operations converge to the latest acknowledged selection");
                manager.Roblox.Deadline = DateTime.UtcNow.AddSeconds(-1); manager.Roblox.Stop(); manager.Roblox.Deadline = DateTime.UtcNow.AddSeconds(-1); manager.Poll();
                check(manager.Roblox.StateKey == "PolicyUnknown", "An acknowledgement timeout never falsely reports a completed stop");
                runtime.Crash = true; manager.Poll();
                check(manager.Discord.StateKey == "Failed" && manager.Roblox.StateKey == "Failed" && !manager.IsRunning, "Unexpected worker exit reaches both service views");
            }
        }
    }
}
