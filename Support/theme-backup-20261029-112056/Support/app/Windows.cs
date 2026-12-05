using System;
using System.Drawing;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal sealed class DpiButton : Button
    {
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(BackColor);
            using (Pen border = new Pen(Enabled ? Color.FromArgb(88, 108, 140) : Color.FromArgb(48, 59, 79)))
                args.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Color.FromArgb(118, 134, 154), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && Enabled) ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }
    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(17, 23, 40);
        public static readonly Color Surface = Color.FromArgb(28, 36, 57);
        public static readonly Color Accent = Color.FromArgb(0, 220, 207);
        public static readonly Color Muted = Color.FromArgb(166, 180, 200);
        public static Button Button(string key, int width)
        {
            Button button = new DpiButton();
            button.Text = Texts.Get(key); button.Name = key; button.Width = width; button.Height = 40;
            button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Color.FromArgb(70, 84, 111);
            button.BackColor = Surface; button.ForeColor = Color.White; button.Margin = new Padding(0, 0, 10, 0);
            button.Cursor = Cursors.Hand; button.UseVisualStyleBackColor = false;
            return button;
        }
        public static Label Label(string text, int size, Color color)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = color, Font = new Font("Segoe UI", size, FontStyle.Regular), BackColor = Color.Transparent };
        }
    }

    internal sealed class LogWindow : Form
    {
        private readonly LogBuffer buffer;
        private readonly RichTextBox output;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Button pause;
        private bool paused;
        private long revision = -1;
        internal string VisibleLog { get { return output.Text; } }
        public LogWindow(LogBuffer logs, Icon icon)
        {
            buffer = logs; Text = Texts.Get("LogsTitle"); Icon = icon; BackColor = Theme.Background;
            ForeColor = Color.White; Font = new Font("Segoe UI", 10); MinimumSize = new Size(650, 350); Size = new Size(880, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Panel toolbar = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(14, 10, 14, 10) };
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
            pause = Theme.Button("Pause", 160); pause.Click += delegate { paused = !paused; pause.Text = Texts.Get(paused ? "Resume" : "Pause"); };
            Button clear = Theme.Button("Clear", 140); clear.Click += delegate { buffer.Clear(); };
            actions.Controls.Add(pause); actions.Controls.Add(clear); toolbar.Controls.Add(actions);
            Label hint = Theme.Label(Texts.Get("LogHint"), 9, Theme.Muted); hint.Dock = DockStyle.Bottom; hint.AutoSize = false; hint.Height = 42; hint.Padding = new Padding(14, 8, 0, 0);
            output = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BackColor = Color.FromArgb(11, 16, 28), ForeColor = Color.FromArgb(207, 227, 232), Font = new Font("Consolas", 10), BorderStyle = BorderStyle.None, DetectUrls = false };
            Controls.Add(output); Controls.Add(toolbar); Controls.Add(hint);
            timer = new System.Windows.Forms.Timer { Interval = 350 }; timer.Tick += delegate { RefreshLog(); }; timer.Start();
        }
        internal void RefreshLog()
        {
            if (paused) return;
            long version; string snapshot = buffer.Snapshot(out version);
            if (revision == version) return;
            bool atEnd = output.SelectionStart >= Math.Max(0, output.TextLength - 2);
            int selection = output.SelectionStart; int length = output.SelectionLength;
            output.Text = snapshot; revision = version;
            if (atEnd) { output.SelectionStart = output.TextLength; output.ScrollToCaret(); }
            else { output.Select(Math.Min(selection, output.TextLength), Math.Min(length, Math.Max(0, output.TextLength - selection))); }
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class MainWindow : Form
    {
        private readonly IEngine engine;
        private readonly IStartupManager startup;
        private readonly LogBuffer logs;
        private readonly Icon artwork;
        private readonly Image headerArtwork;
        private readonly bool launchHidden;
        private readonly bool autoStart;
        private readonly System.Threading.EventWaitHandle showRequest;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip trayMenu;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Label status;
        private readonly Label startupStatus;
        internal readonly Button StartButton;
        internal readonly Button StopButton;
        internal readonly Button LogsButton;
        internal readonly Button EnableButton;
        internal readonly Button DisableButton;
        private readonly Button recalibrate;
        internal readonly ToolStripMenuItem EnableMenu;
        internal readonly ToolStripMenuItem DisableMenu;
        private bool exiting;
        private LogWindow logWindow;
        internal string StateKey { get; private set; }
        internal bool TrayVisible { get { return tray.Visible; } }

        public MainWindow(IEngine worker, IStartupManager startupManager, LogBuffer buffer, bool startAutomatically, bool hidden, System.Threading.EventWaitHandle request)
        {
            engine = worker; startup = startupManager; logs = buffer; autoStart = startAutomatically; launchHidden = hidden; showRequest = request;
            artwork = Assets.LoadIcon(); Icon = artwork;
            Text = Texts.Get("Title"); Font = new Font("Segoe UI", 10); BackColor = Theme.Background; ForeColor = Color.White;
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(640, 405); MinimumSize = new Size(656, 444); MaximumSize = new Size(880, 580);
            StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 6 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 59));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel header = new Panel { Dock = DockStyle.Fill };
            headerArtwork = Assets.LoadArtwork();
            PictureBox logo = new PictureBox { Image = headerArtwork, Size = new Size(48, 48), SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(0, 0) };
            Label title = Theme.Label(Texts.Get("Title"), 21, Color.White); title.Location = new Point(64, -2);
            Label subtitle = Theme.Label(Texts.Get("Subtitle"), 10, Theme.Muted); subtitle.Location = new Point(66, 38);
            header.Controls.Add(logo); header.Controls.Add(title); header.Controls.Add(subtitle);
            status = Theme.Label(Texts.Get("Idle"), 12, Theme.Accent); status.Dock = DockStyle.Fill; status.AutoSize = false; status.Padding = new Padding(14, 15, 0, 0); status.BackColor = Theme.Surface;
            FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
            StartButton = Theme.Button("Start", 92); StartButton.ForeColor = Theme.Accent;
            StopButton = Theme.Button("Stop", 92); LogsButton = Theme.Button("Logs", 146); recalibrate = Theme.Button("Recalibrate", 186);
            StartButton.Click += delegate { StartEngine(false); }; StopButton.Click += delegate { StopEngine(); }; LogsButton.Click += delegate { ShowLogs(); }; recalibrate.Click += delegate { StartEngine(true); };
            controls.Controls.Add(StartButton); controls.Controls.Add(StopButton); controls.Controls.Add(LogsButton); controls.Controls.Add(recalibrate);
            Panel startupInfo = new Panel { Dock = DockStyle.Fill };
            startupStatus = Theme.Label(Texts.Get("StartupUnknown"), 11, Color.White); startupStatus.Location = new Point(0, 9);
            Label description = Theme.Label(Texts.Get("StartupDescription"), 9, Theme.Muted); description.Location = new Point(0, 34);
            startupInfo.Controls.Add(startupStatus); startupInfo.Controls.Add(description);
            FlowLayoutPanel startupControls = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
            EnableButton = Theme.Button("EnableStartup", 206); DisableButton = Theme.Button("DisableStartup", 270);
            EnableButton.Click += delegate { ChangeStartup(true); }; DisableButton.Click += delegate { ChangeStartup(false); };
            startupControls.Controls.Add(EnableButton); startupControls.Controls.Add(DisableButton);
            Label footer = Theme.Label(Texts.Get("TrayHint") + Environment.NewLine + Texts.Get("StartupMoved"), 9, Theme.Muted); footer.Dock = DockStyle.Fill; footer.AutoSize = false;
            layout.Controls.Add(header, 0, 0); layout.Controls.Add(status, 0, 1); layout.Controls.Add(controls, 0, 2); layout.Controls.Add(startupInfo, 0, 3); layout.Controls.Add(startupControls, 0, 4); layout.Controls.Add(footer, 0, 5); Controls.Add(layout);
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(Texts.Get("Open"), null, delegate { RestoreWindow(); });
            trayMenu.Items.Add(Texts.Get("Logs"), null, delegate { ShowLogs(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            EnableMenu = new ToolStripMenuItem(Texts.Get("EnableStartup")); EnableMenu.Click += delegate { ChangeStartup(true); };
            DisableMenu = new ToolStripMenuItem(Texts.Get("DisableStartup")); DisableMenu.Click += delegate { ChangeStartup(false); };
            trayMenu.Items.Add(EnableMenu); trayMenu.Items.Add(DisableMenu); trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(Texts.Get("Exit"), null, delegate { ExitApplication(); });
            trayMenu.Opening += delegate { RefreshStartup(); };
            tray = new NotifyIcon { Icon = artwork, Text = Texts.Get("Title"), ContextMenuStrip = trayMenu, Visible = true };
            tray.DoubleClick += delegate { RestoreWindow(); };
            engine.StateChanged += UpdateState;
            timer = new System.Windows.Forms.Timer { Interval = 250 };
            timer.Tick += delegate {
                try { engine.Poll(); } catch (Exception exception) { logs.Add(exception.Message); UpdateState("Failed"); }
                if (showRequest != null && showRequest.WaitOne(0)) RestoreWindow();
                if (exiting && !engine.IsRunning) Close();
            };
            timer.Start(); UpdateState("Idle");
        }

        protected override void OnShown(EventArgs args)
        {
            base.OnShown(args); RefreshStartup();
            if (launchHidden) Hide();
            if (autoStart) BeginInvoke((Action)delegate { StartEngine(false); });
        }
        private void StartEngine(bool force)
        {
            if (exiting || engine.IsRunning) return;
            try { engine.Start(force); } catch (Exception exception) { logs.Add(exception.ToString()); UpdateState("Failed"); ShowLogs(); }
        }
        private void StopEngine() { try { engine.Stop(); } catch (Exception exception) { ShowError(exception); } }
        private void UpdateState(string key)
        {
            StateKey = key; status.Text = Texts.Get(key);
            status.ForeColor = key == "Failed" ? Color.FromArgb(255, 151, 145) : Theme.Accent;
            StartButton.Enabled = !engine.IsRunning && !exiting; recalibrate.Enabled = StartButton.Enabled;
            StopButton.Enabled = engine.IsRunning && key != "Stopping" && !exiting;
            if (exiting) status.Text = Texts.Get("Closing");
        }
        private void RefreshStartup()
        {
            try
            {
                bool enabled = startup.IsEnabled();
                startupStatus.Text = Texts.Get(enabled ? "StartupOn" : "StartupOff");
                EnableButton.Enabled = EnableMenu.Enabled = !enabled;
                DisableButton.Enabled = DisableMenu.Enabled = enabled;
            }
            catch (Exception exception)
            {
                startupStatus.Text = Texts.Get("StartupUnknown"); logs.Add("[STARTUP] " + exception.Message);
                EnableButton.Enabled = EnableMenu.Enabled = true; DisableButton.Enabled = DisableMenu.Enabled = true;
            }
        }
        private void ChangeStartup(bool enabled)
        {
            try { if (enabled) startup.Enable(); else startup.Disable(); RefreshStartup(); }
            catch (Exception exception) { ShowError(exception); RefreshStartup(); }
        }
        private void ShowError(Exception exception) { logs.Add(exception.ToString()); MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        internal LogWindow ShowLogs()
        {
            if (logWindow == null || logWindow.IsDisposed) logWindow = new LogWindow(logs, artwork);
            logWindow.Show(); logWindow.RefreshLog(); logWindow.Activate(); return logWindow;
        }
        internal void RestoreWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }
        internal void ExitApplication()
        {
            if (exiting) return;
            exiting = true; RestoreWindow();
            if (logWindow != null && !logWindow.IsDisposed) logWindow.Close();
            StopEngine(); UpdateState(StateKey);
            if (!engine.IsRunning) Close();
        }
        protected override void OnResize(EventArgs args) { base.OnResize(args); if (WindowState == FormWindowState.Minimized) Hide(); }
        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (!exiting && args.CloseReason == CloseReason.UserClosing) { args.Cancel = true; Hide(); return; }
            if (engine.IsRunning) engine.Stop();
            base.OnFormClosing(args);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose(); tray.Visible = false; tray.Dispose(); trayMenu.Dispose();
                if (logWindow != null) logWindow.Dispose();
                engine.StateChanged -= UpdateState; artwork.Dispose(); headerArtwork.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
