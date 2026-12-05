using System;
using System.Drawing;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal sealed class DarkTabs : TabControl
    {
        public DarkTabs() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(Theme.Background);
            for (int i = 0; i < TabPages.Count; i++)
                OnDrawItem(new DrawItemEventArgs(args.Graphics, Font, GetTabRect(i), i, i == SelectedIndex ? DrawItemState.Selected : DrawItemState.None));
        }
        protected override void OnSelectedIndexChanged(EventArgs args) { base.OnSelectedIndexChanged(args); Invalidate(); }
    }
    internal sealed class ServicePanel : Panel
    {
        private readonly ServiceSession session;
        private readonly Label state;
        private readonly RichTextBox output;
        private long revision = -1;
        private bool paused;
        internal readonly Button StartButton;
        internal readonly Button StopButton;
        internal readonly Button CheckButton;
        internal string VisibleLog { get { return output.Text; } }
        public ServicePanel(ServiceSession service)
        {
            session = service; Dock = DockStyle.Fill; BackColor = Theme.Background; Padding = new Padding(14);
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            state = Theme.Label("", 11, Color.White); state.AutoSize = false; state.Dock = DockStyle.Fill; state.TextAlign = ContentAlignment.MiddleLeft;
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            StartButton = Theme.Button("Start", 154); StartButton.Text = service.Definition.Id + " " + Texts.Get("Start");
            StopButton = Theme.Button("Stop", 154); StopButton.Text = service.Definition.Id + " " + Texts.Get("Stop");
            CheckButton = Theme.Button("CheckConnection", 166);
            Button pause = Theme.Button("Pause", 130);
            pause.Click += delegate { paused = !paused; pause.Text = Texts.Get(paused ? "Resume" : "Pause"); };
            StartButton.Click += delegate { Run(delegate { session.Start(false); }); };
            StopButton.Click += delegate { Run(delegate { session.Stop(); }); };
            CheckButton.Click += delegate { Run(delegate { session.Start(true); }); };
            actions.Controls.AddRange(new Control[] { StartButton, StopButton, CheckButton, pause });
            Label hint = Theme.Label(Texts.Get(service.Definition.Id == "Roblox" ? "RobloxScope" : "DiscordScope"), 9, Theme.Muted);
            hint.AutoSize = false; hint.Dock = DockStyle.Fill;
            output = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BackColor = Color.FromArgb(13, 13, 13), ForeColor = Color.FromArgb(224, 232, 225), Font = new Font("Consolas", 10), BorderStyle = BorderStyle.None, DetectUrls = false, AccessibleName = service.Definition.Id + " live output" };
            layout.Controls.Add(state, 0, 0); layout.Controls.Add(actions, 0, 1); layout.Controls.Add(hint, 0, 2); layout.Controls.Add(output, 0, 3);
            Controls.Add(layout); session.StateChanged += OnState; OnState(session.StateKey);
        }
        private void Run(Action action) { try { action(); } catch (Exception exception) { session.Log(exception.Message); OnState(session.StateKey); } }
        private void OnState(string key)
        {
            state.Text = session.Definition.Id + ": " + Texts.Get(key == "Running" ? "ServiceReady" : key);
            state.ForeColor = key == "Failed" || key == "Degraded" || key == "PolicyUnknown" ? Color.FromArgb(255, 186, 115) : Color.White;
            StartButton.Enabled = !session.IsRunning;
            StopButton.Enabled = session.IsRunning && key != "Stopping";
            CheckButton.Enabled = session.Desired && (key == "Running" || key == "Degraded");
            ((DpiButton)StartButton).IsActive = session.Desired;
            ((DpiButton)StopButton).IsActive = key == "Stopping";
        }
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
        private readonly bool automatic;
        private readonly bool hidden;
        private readonly System.Threading.EventWaitHandle showRequest;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Timer timer;
        private readonly Icon icon;
        private readonly Label engineState;
        private readonly Label startupState;
        private readonly Button enable;
        private readonly Button disable;
        private readonly ToolStripMenuItem enableMenu;
        private readonly ToolStripMenuItem disableMenu;
        private bool exiting;
        internal readonly TabControl Tabs;
        internal readonly ServicePanel DiscordPanel;
        internal readonly ServicePanel RobloxPanel;
        public ServicesWindow(SharedEngineManager worker, IStartupManager startupManager, bool startAutomatically, bool launchHidden, System.Threading.EventWaitHandle request)
        {
            manager = worker; startup = startupManager; automatic = startAutomatically; hidden = launchHidden; showRequest = request;
            icon = Assets.LoadIcon(); Icon = icon; Text = Texts.Get("HubTitle"); Font = new Font("Segoe UI", 10);
            BackColor = Theme.Background; ForeColor = Color.White; AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(940, 700); MinimumSize = new Size(850, 650); StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            Panel header = new Panel { Dock = DockStyle.Fill };
            Label title = Theme.Label("Discord + Roblox", 22, Color.White); title.Location = new Point(0, 0);
            engineState = Theme.Label(Texts.Get("SharedIdle"), 10, Theme.Muted); engineState.Location = new Point(2, 43);
            header.Controls.Add(title); header.Controls.Add(engineState);
            Tabs = new DarkTabs { Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed, ItemSize = new Size(155, 36), SizeMode = TabSizeMode.Fixed, AccessibleName = "Service tabs" };
            Tabs.DrawItem += delegate(object sender, DrawItemEventArgs args)
            {
                bool selected = args.Index == Tabs.SelectedIndex;
                using (SolidBrush brush = new SolidBrush(selected ? Color.FromArgb(62, 91, 74) : Theme.Surface)) args.Graphics.FillRectangle(brush, args.Bounds);
                TextRenderer.DrawText(args.Graphics, Tabs.TabPages[args.Index].Text, Font, args.Bounds, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if ((args.State & DrawItemState.Focus) != 0) ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(args.Bounds, -3, -3));
            };
            DiscordPanel = new ServicePanel(manager.Discord); RobloxPanel = new ServicePanel(manager.Roblox);
            TabPage discord = new TabPage("Discord") { BackColor = Theme.Background }; discord.Controls.Add(DiscordPanel);
            TabPage roblox = new TabPage("Roblox") { BackColor = Theme.Background }; roblox.Controls.Add(RobloxPanel);
            Tabs.TabPages.Add(discord); Tabs.TabPages.Add(roblox);
            startupState = Theme.Label("", 10, Theme.Muted); startupState.Dock = DockStyle.Fill; startupState.AutoSize = false; startupState.TextAlign = ContentAlignment.MiddleLeft;
            FlowLayoutPanel settings = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            enable = Theme.Button("EnableStartup", 210); disable = Theme.Button("DisableStartup", 280);
            enable.Click += delegate { ChangeStartup(true); }; disable.Click += delegate { ChangeStartup(false); };
            settings.Controls.Add(enable); settings.Controls.Add(disable);
            layout.Controls.Add(header, 0, 0); layout.Controls.Add(Tabs, 0, 1); layout.Controls.Add(startupState, 0, 2); layout.Controls.Add(settings, 0, 3); Content.Controls.Add(layout);
            menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Color.White, Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) };
            menu.Items.Add(Texts.Get("Open"), null, delegate { RestoreWindow(); });
            menu.Items.Add("Discord", null, delegate { Tabs.SelectedIndex = 0; RestoreWindow(); });
            menu.Items.Add("Roblox", null, delegate { Tabs.SelectedIndex = 1; RestoreWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            enableMenu = new ToolStripMenuItem(Texts.Get("EnableStartup")); enableMenu.Click += delegate { ChangeStartup(true); };
            disableMenu = new ToolStripMenuItem(Texts.Get("DisableStartup")); disableMenu.Click += delegate { ChangeStartup(false); };
            menu.Items.Add(enableMenu); menu.Items.Add(disableMenu); menu.Opening += delegate { RefreshStartup(); };
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(Texts.Get("Exit"), null, delegate { ExitApplication(); });
            tray = new NotifyIcon { Icon = icon, Text = "Discord + Roblox", ContextMenuStrip = menu, Visible = true }; tray.DoubleClick += delegate { RestoreWindow(); };
            timer = new Timer { Interval = 200 };
            timer.Tick += delegate
            {
                try { manager.Poll(); } catch (Exception exception) { manager.Discord.Log(exception.Message); manager.Roblox.Log(exception.Message); }
                DiscordPanel.RefreshLog(); RobloxPanel.RefreshLog();
                engineState.Text = manager.IsRunning ? Texts.Get("SharedRunning") + " | PID " + manager.ProcessId : Texts.Get("SharedIdle");
                if (showRequest != null && showRequest.WaitOne(0)) RestoreWindow();
                if (exiting && !manager.IsRunning) Close();
            }; timer.Start();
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
        }
        private void ChangeStartup(bool enabled)
        {
            try { if (enabled) startup.Enable(); else startup.Disable(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStartup();
        }
        internal void RestoreWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }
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
