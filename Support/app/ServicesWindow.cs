using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal static class BoardColors
    {
        private static Color Rgb(int value) { return Color.FromArgb(255, Color.FromArgb(value)); }
        internal static Color Background(bool dark) { return Rgb(dark ? 0x25201e : 0xf5efe4); }
        internal static Color Surface(bool dark) { return Rgb(dark ? 0x342b27 : 0xfffcf5); }
        internal static Color Ink(bool dark) { return Rgb(dark ? 0xf5e9df : 0x28231e); }
        internal static Color Muted(bool dark) { return Rgb(dark ? 0xc6b5ac : 0x635b50); }
        internal static Color Action(bool dark) { return Rgb(dark ? 0x513b31 : 0xf0dbcd); }
        internal static Color Status(string key, bool dark)
        {
            switch (key)
            {
                case "Running": return Rgb(dark ? 0xa7e4b6 : 0x216238);
                case "Failed": return Rgb(dark ? 0xffafa0 : 0xa4382a);
                case "Degraded":
                case "PolicyUnknown":
                case "Starting":
                case "Stopping":
                case "Checking": return Rgb(dark ? 0xf3ca87 : 0x795212);
                case "Covered": return Rgb(dark ? 0xd9bfff : 0x62409d);
                default: return Muted(dark);
            }
        }
        internal static void StyleButton(Button button, bool dark)
        {
            button.BackColor = Action(dark);
            button.ForeColor = Ink(dark);
        }
    }
    internal sealed class DarkTabs : TabControl
    {
        internal Color CanvasColor { get; set; }
        public DarkTabs() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(CanvasColor);
            for (int i = 0; i < TabPages.Count; i++)
                OnDrawItem(new DrawItemEventArgs(args.Graphics, Font, GetTabRect(i), i, i == SelectedIndex ? DrawItemState.Selected : DrawItemState.None));
        }
        protected override void OnSelectedIndexChanged(EventArgs args) { base.OnSelectedIndexChanged(args); Invalidate(); }
    }
    internal sealed class ServicePanel : Panel
    {
        private readonly ServiceSession session;
        private readonly Label name;
        private readonly Label state;
        private readonly Label detail;
        private readonly Label hint;
        private readonly RichTextBox output;
        private readonly Button pause;
        private bool dark;
        private long revision = -1;
        private bool paused;
        private bool covered;
        internal readonly Panel Card;
        internal readonly Button StartButton;
        internal readonly Button StopButton;
        internal readonly Button CheckButton;
        internal string VisibleLog { get { return output.Text; } }
        public ServicePanel(ServiceSession service)
        {
            session = service; Dock = DockStyle.Fill; Padding = new Padding(12);
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            string serviceName = service.Definition.Id == "GeneralWeb" ? Texts.Get("GeneralWeb") : service.Definition.Id;
            Card = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 9, 14, 10), Margin = new Padding(4, 0, 4, 8), BorderStyle = BorderStyle.FixedSingle, AccessibleName = serviceName };
            TableLayoutPanel cardLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            name = Theme.Label(serviceName, 15, Color.Empty);
            state = Theme.Label("", 11, Color.Empty); state.Dock = DockStyle.Fill;
            state.Font = new Font(state.Font, FontStyle.Bold);
            state.TextAlign = ContentAlignment.MiddleLeft;
            Panel cardActions = new Panel { Dock = DockStyle.Fill, Margin = new Padding(3, 5, 3, 0) };
            StartButton = Theme.Button("Start", 143);
            StopButton = Theme.Button("Stop", 143); StopButton.AccessibleName = serviceName + " " + StopButton.Text;
            StartButton.Dock = StopButton.Dock = DockStyle.Left;
            cardActions.Controls.Add(StartButton); cardActions.Controls.Add(StopButton);
            cardLayout.Controls.Add(name, 0, 0); cardLayout.Controls.Add(state, 0, 1); cardLayout.Controls.Add(cardActions, 0, 2);
            Card.Controls.Add(cardLayout);

            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            CheckButton = Theme.Button("CheckConnection", 166); CheckButton.Height = 30;
            pause = Theme.Button("Pause", 130); pause.Height = 30;
            pause.Click += delegate { paused = !paused; pause.Text = Texts.Get(paused ? "Resume" : "Pause"); };
            StartButton.Click += delegate { Run(delegate { session.Start(false); }); };
            StopButton.Click += delegate { Run(delegate { session.Stop(); }); };
            CheckButton.Click += delegate { Run(delegate { session.Start(true); }); };
            actions.Controls.AddRange(new Control[] { CheckButton, pause });
            detail = Theme.Label("", 10, Color.Empty); detail.AutoSize = false; detail.Dock = DockStyle.Fill;
            hint = Theme.Label(Texts.Get(service.Definition.Id == "GeneralWeb" ? "GeneralScope" : service.Definition.Id == "Roblox" ? "RobloxScope" : "DiscordScope"), 9, Color.Empty);
            hint.AutoSize = false; hint.Dock = DockStyle.Fill;
            output = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BackColor = Color.FromArgb(13, 13, 13), ForeColor = Color.FromArgb(224, 232, 225), Font = new Font("Consolas", 10), BorderStyle = BorderStyle.None, DetectUrls = false, AccessibleName = service.Definition.Id + " live output" };
            layout.Controls.Add(detail, 0, 0); layout.Controls.Add(actions, 0, 1); layout.Controls.Add(hint, 0, 2); layout.Controls.Add(output, 0, 3);
            Controls.Add(layout); session.StateChanged += OnState; OnState(session.StateKey);
        }
        private void Run(Action action) { try { action(); } catch (Exception exception) { session.Log(exception.Message); OnState(session.StateKey); } }
        private void OnState(string key)
        {
            string badge = covered ? "Covered" : key == "Idle" ? "Stopped" : key;
            state.Text = Texts.Get("Board" + badge);
            state.ForeColor = BoardColors.Status(badge, dark);
            detail.Text = Texts.Get(covered ? "CoveredByGeneral" : key == "Running" ? (session.Definition.Id == "GeneralWeb" ? "GeneralReady" : "ServiceReady") : key);
            StartButton.Text = Texts.Get(covered ? "BoardCovered" : key == "Failed" ? "Retry" : "Start");
            StartButton.AccessibleName = name.Text + " " + StartButton.Text;
            StartButton.Visible = covered || !session.IsRunning;
            StopButton.Visible = !covered && session.IsRunning;
            StartButton.Enabled = !covered && !session.IsRunning;
            StopButton.Enabled = !covered && session.IsRunning && key != "Stopping";
            CheckButton.Enabled = !covered && session.Desired && (key == "Running" || key == "Degraded");
        }
        internal void SetTheme(bool darkTheme)
        {
            dark = darkTheme;
            BackColor = Card.BackColor = BoardColors.Surface(dark);
            name.ForeColor = detail.ForeColor = output.ForeColor = BoardColors.Ink(dark);
            hint.ForeColor = BoardColors.Muted(dark);
            output.BackColor = BoardColors.Background(dark);
            foreach (Button button in new[] { StartButton, StopButton, CheckButton, pause })
                BoardColors.StyleButton(button, dark);
            OnState(session.StateKey);
        }
        internal void SetCovered(bool value) { if (covered != value) { covered = value; OnState(session.StateKey); } }
        internal void RefreshLog()
        {
            if (paused) return;
            long version; string snapshot = session.Logs.Snapshot(out version);
            if (version == revision) return;
            bool atEnd = output.SelectionStart >= Math.Max(0, output.TextLength - 2);
            int selection = output.SelectionStart, length = output.SelectionLength;
            output.Text = snapshot; revision = version;
            if (atEnd) { output.SelectionStart = output.TextLength; output.ScrollToCaret(); }
            else output.Select(Math.Min(selection, output.TextLength), Math.Min(length, Math.Max(0, output.TextLength - selection)));
        }
        protected override void Dispose(bool disposing) { if (disposing) session.StateChanged -= OnState; base.Dispose(disposing); }
    }

    internal sealed class ServicesWindow : DarkWindow
    {
        private readonly SharedEngineManager manager;
        private readonly IStartupManager startup;
        private readonly IStartupManager launch;
        private readonly Button launchToggle;
        private readonly Button cleanDriver;
        private readonly bool inspectDriver;
        private string driverText = "";
        private int driverTicks;
        private readonly bool automatic;
        private readonly bool hidden;
        private readonly System.Threading.EventWaitHandle showRequest;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Timer timer;
        private readonly Icon icon;
        private readonly Label title;
        private readonly Label engineState;
        private readonly Label startupState;
        private readonly Button enable;
        private readonly Button disable;
        private readonly ToolStripMenuItem enableMenu;
        private readonly ToolStripMenuItem disableMenu;
        private bool exiting;
        internal readonly CheckBox DarkTheme;
        internal readonly DarkTabs Tabs;
        internal readonly ServicePanel DiscordPanel;
        internal readonly ServicePanel RobloxPanel;
        internal readonly ServicePanel GeneralPanel;
        public ServicesWindow(SharedEngineManager worker, IStartupManager startupManager, bool startAutomatically, bool launchHidden, System.Threading.EventWaitHandle request, IStartupManager launchManager = null, bool showDriver = false)
        {
            inspectDriver = showDriver;
            manager = worker; startup = startupManager; launch = launchManager; automatic = startAutomatically; hidden = launchHidden; showRequest = request;
            icon = Assets.LoadIcon(); Icon = icon; Text = Texts.Get("HubTitle"); Font = new Font("Segoe UI", 10);
            if (hidden) { Opacity = 0; ShowInTaskbar = false; }
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(940, 700); MinimumSize = new Size(850, 650); StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 142));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            Panel header = new Panel { Dock = DockStyle.Fill };
            title = Theme.Label(Texts.Get("ServiceBoard"), 23, Color.Empty); title.Location = new Point(0, 0);
            engineState = Theme.Label(manager.IsRunning ? Texts.Get(manager.GeneralCoverage ? "SharedGeneral" : "SharedRunning") + " | PID " + manager.ProcessId : Texts.Get("SharedIdle"), 10, Theme.Muted); engineState.Location = new Point(2, 43);
            DarkTheme = new CheckBox { Text = Texts.Get("DarkTheme"), Dock = DockStyle.Right, Width = 118, TextAlign = ContentAlignment.MiddleLeft };
            cleanDriver = Theme.Button("CleanDriver", 190); cleanDriver.Dock = DockStyle.Right; cleanDriver.Visible = inspectDriver;
            cleanDriver.Click += delegate { CleanDriver(); };
            engineState.AutoSize = false; engineState.Size = new Size(560, 24);
            header.Controls.Add(title); header.Controls.Add(engineState); header.Controls.Add(DarkTheme); header.Controls.Add(cleanDriver);
            Tabs = new DarkTabs { Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed, ItemSize = new Size(155, 36), SizeMode = TabSizeMode.Fixed, AccessibleName = "Service tabs" };
            Tabs.DrawItem += delegate(object sender, DrawItemEventArgs args)
            {
                bool selected = args.Index == Tabs.SelectedIndex;
                using (SolidBrush brush = new SolidBrush(selected ? BoardColors.Action(DarkTheme.Checked) : BoardColors.Surface(DarkTheme.Checked))) args.Graphics.FillRectangle(brush, args.Bounds);
                TextRenderer.DrawText(args.Graphics, Tabs.TabPages[args.Index].Text, Font, args.Bounds, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if ((args.State & DrawItemState.Focus) != 0) ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(args.Bounds, -3, -3));
            };
            DiscordPanel = new ServicePanel(manager.Discord); RobloxPanel = new ServicePanel(manager.Roblox); GeneralPanel = new ServicePanel(manager.GeneralWeb);
            TabPage discord = new TabPage("Discord") { BackColor = Theme.Background }; discord.Controls.Add(DiscordPanel);
            TabPage roblox = new TabPage("Roblox") { BackColor = Theme.Background }; roblox.Controls.Add(RobloxPanel);
            TabPage general = new TabPage(Texts.Get("GeneralWeb")) { BackColor = Theme.Background }; general.Controls.Add(GeneralPanel);
            Tabs.TabPages.Add(discord); Tabs.TabPages.Add(roblox); Tabs.TabPages.Add(general);
            TableLayoutPanel cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            for (int column = 0; column < 3; column++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            cards.Controls.Add(DiscordPanel.Card, 0, 0);
            cards.Controls.Add(RobloxPanel.Card, 1, 0);
            cards.Controls.Add(GeneralPanel.Card, 2, 0);
            startupState = Theme.Label("", 10, Theme.Muted); startupState.Dock = DockStyle.Fill; startupState.AutoSize = false; startupState.TextAlign = ContentAlignment.MiddleLeft;
            FlowLayoutPanel settings = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            enable = Theme.Button("EnableStartup", 210); disable = Theme.Button("DisableStartup", 280);
            enable.Click += delegate { ChangeStartup(true); }; disable.Click += delegate { ChangeStartup(false); };
            settings.Controls.Add(enable); settings.Controls.Add(disable);
            launchToggle = Theme.Button("NoUacEnable", 250); launchToggle.Visible = launch != null;
            launchToggle.Click += delegate { ChangeLaunch(); };
            settings.Controls.Add(launchToggle);
            layout.Controls.Add(header, 0, 0); layout.Controls.Add(cards, 0, 1); layout.Controls.Add(Tabs, 0, 2); layout.Controls.Add(startupState, 0, 3); layout.Controls.Add(settings, 0, 4); Content.Controls.Add(layout);
            DarkTheme.CheckedChanged += delegate { ApplyTheme(); };
            ApplyTheme();
            DiscordPanel.SetCovered(manager.GeneralCoverage); RobloxPanel.SetCovered(manager.GeneralCoverage);
            menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Color.White, Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) };
            menu.Items.Add(Texts.Get("Open"), null, delegate { RestoreWindow(); });
            menu.Items.Add("Discord", null, delegate { Tabs.SelectedIndex = 0; RestoreWindow(); });
            menu.Items.Add("Roblox", null, delegate { Tabs.SelectedIndex = 1; RestoreWindow(); });
            menu.Items.Add(Texts.Get("GeneralWeb"), null, delegate { Tabs.SelectedIndex = 2; RestoreWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            enableMenu = new ToolStripMenuItem(Texts.Get("EnableStartup")); enableMenu.Click += delegate { ChangeStartup(true); };
            disableMenu = new ToolStripMenuItem(Texts.Get("DisableStartup")); disableMenu.Click += delegate { ChangeStartup(false); };
            menu.Items.Add(enableMenu); menu.Items.Add(disableMenu); menu.Opening += delegate { RefreshStartup(); };
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(Texts.Get("Exit"), null, delegate { ExitApplication(); });
            tray = new NotifyIcon { Icon = icon, Text = "Discord + Roblox", ContextMenuStrip = menu, Visible = true }; tray.DoubleClick += delegate { RestoreWindow(); };
            timer = new Timer { Interval = 200 };
            timer.Tick += delegate
            {
                try { manager.Poll(); } catch (Exception exception) { foreach (ServiceSession service in manager.Services) service.Log(exception.Message); }
                DiscordPanel.SetCovered(manager.GeneralCoverage); RobloxPanel.SetCovered(manager.GeneralCoverage);
                DiscordPanel.RefreshLog(); RobloxPanel.RefreshLog(); GeneralPanel.RefreshLog();
                if (inspectDriver && driverTicks-- <= 0) { driverTicks = 10; RefreshDriver(); }
                cleanDriver.Enabled = !manager.IsRunning;
                string engineText = (manager.IsRunning ? Texts.Get(manager.GeneralCoverage ? "SharedGeneral" : "SharedRunning") + " | PID " + manager.ProcessId : Texts.Get("SharedIdle")) + driverText;
                if (engineState.Text != engineText) engineState.Text = engineText;
                if (showRequest != null && showRequest.WaitOne(0)) RestoreWindow();
                if (exiting && !manager.IsRunning) Close();
            }; timer.Start();
        }
        private void ApplyTheme()
        {
            bool dark = DarkTheme.Checked;
            BackColor = Content.BackColor = Tabs.CanvasColor = BoardColors.Background(dark);
            ForeColor = title.ForeColor = DarkTheme.ForeColor = BoardColors.Ink(dark);
            engineState.ForeColor = startupState.ForeColor = BoardColors.Muted(dark);
            foreach (TabPage page in Tabs.TabPages) page.BackColor = BoardColors.Surface(dark);
            BoardColors.StyleButton(enable, dark);
            BoardColors.StyleButton(disable, dark);
            BoardColors.StyleButton(launchToggle, dark);
            BoardColors.StyleButton(cleanDriver, dark);
            DiscordPanel.SetTheme(dark); RobloxPanel.SetTheme(dark); GeneralPanel.SetTheme(dark);
            Tabs.Invalidate();
        }
        protected override void OnShown(EventArgs args)
        {
            base.OnShown(args); RefreshStartup(); if (hidden) Hide();
            if (automatic) BeginInvoke((Action)delegate { try { manager.Discord.Start(false); } catch (Exception exception) { manager.Discord.Log(exception.Message); } });
        }
        private void RefreshStartup()
        {
            try { bool enabled = startup.IsEnabled(); startupState.Text = Texts.Get(enabled ? "StartupOn" : "StartupOff"); enable.Enabled = enableMenu.Enabled = !enabled; disable.Enabled = disableMenu.Enabled = enabled; }
            catch (Exception exception) { startupState.Text = Texts.Get("StartupUnknown"); manager.Discord.Log("[STARTUP] " + exception.Message); }
            if (launch == null) return;
            try { launchToggle.Text = Texts.Get(launch.IsEnabled() ? "NoUacDisable" : "NoUacEnable"); launchToggle.Enabled = true; }
            catch (Exception exception) { launchToggle.Enabled = false; manager.Discord.Log("[LAUNCH] " + exception.Message); }
        }
        private void RefreshDriver()
        {
            string foreign, state;
            try { state = DriverOwnership.Describe(out foreign); }
            catch (Exception) { state = "Unknown"; }
            driverText = " | " + Texts.Get("Driver" + state);
        }
        private void CleanDriver()
        {
            if (manager.IsRunning) return; // The button is disabled while the shared engine runs.
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> skipped = DriverOwnership.ForceCleanup(false);
                bool confirmed = skipped.Count > 0 && MessageBox.Show(this, String.Format(Texts.Get("DriverForeignConfirm"), String.Join("\n", skipped.ToArray())), Texts.Get("CleanDriver"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                if (confirmed) DriverOwnership.ForceCleanup(true);
                string foreign; string state = DriverOwnership.Describe(out foreign);
                MessageBox.Show(this, Texts.Get(state == "None" ? "DriverCleaned" : skipped.Count > 0 && !confirmed ? "DriverForeignKept" : "DriverStillLoaded"), Texts.Get("CleanDriver"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { Cursor = Cursors.Default; driverTicks = 0; }
        }
        private void ChangeLaunch()
        {
            try { if (launch.IsEnabled()) launch.Disable(); else launch.Enable(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStartup();
        }
        private void ChangeStartup(bool enabled)
        {
            try { if (enabled) startup.Enable(); else startup.Disable(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStartup();
        }
        internal void RestoreWindow() { Opacity = 1; ShowInTaskbar = true; Show(); WindowState = FormWindowState.Normal; Activate(); }
        internal void ExitApplication() { if (exiting) return; exiting = true; manager.Stop(); if (!manager.IsRunning) Close(); }
        protected override void OnResize(EventArgs args) { base.OnResize(args); if (WindowState == FormWindowState.Minimized) Hide(); }
        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (!exiting && args.CloseReason == CloseReason.UserClosing) { args.Cancel = true; Hide(); return; }
            manager.Stop(); base.OnFormClosing(args);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); tray.Visible = false; tray.Dispose(); menu.Dispose(); icon.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
