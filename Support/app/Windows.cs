using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    internal class DarkWindow : Form
    {
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr first, IntPtr second);
        protected readonly Panel Content;
        private readonly Label caption;
        private readonly Image captionArtwork;
        private readonly Panel bar;
        private readonly CaptionButton[] captionButtons;
        private Color frameColor = Color.FromArgb(105, 105, 105);
        public DarkWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(2);
            Content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
            bar = new Panel { Name = "WindowCaption", Dock = DockStyle.Top, Height = 36, BackColor = Color.Black };
            caption = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9), Padding = new Padding(4, 0, 0, 0) };
            captionArtwork = Assets.LoadArtwork();
            PictureBox icon = new PictureBox { Dock = DockStyle.Left, Width = 30, Image = captionArtwork, SizeMode = PictureBoxSizeMode.Zoom, Padding = new Padding(7, 10, 1, 10) };
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 138, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            CaptionButton minimize = new CaptionButton("Minimize");
            CaptionButton maximize = new CaptionButton("Maximize");
            CaptionButton close = new CaptionButton("Close");
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            maximize.Click += delegate { ToggleMaximize(); };
            close.Click += delegate { Close(); };
            actions.Controls.Add(minimize); actions.Controls.Add(maximize); actions.Controls.Add(close);
            captionButtons = new[] { minimize, maximize, close };
            MouseEventHandler drag = delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left && args.Clicks == 1) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            };
            bar.MouseDown += drag; caption.MouseDown += drag; icon.MouseDown += drag;
            caption.DoubleClick += delegate { ToggleMaximize(); }; bar.DoubleClick += delegate { ToggleMaximize(); };
            bar.Controls.Add(caption); bar.Controls.Add(actions); bar.Controls.Add(icon);
            Controls.Add(Content); Controls.Add(bar);
        }
        private void ToggleMaximize()
        {
            MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }
        /// <summary>Lets a themed window recolor the caption bar, its buttons and the outer frame.</summary>
        protected void SetChrome(Color background, Color ink, Color hover, Color frame)
        {
            bar.BackColor = background; caption.ForeColor = ink; frameColor = frame;
            foreach (CaptionButton button in captionButtons) { button.Normal = background; button.Hover = hover; button.Ink = ink; button.Invalidate(); }
            Invalidate();
        }
        protected override void OnTextChanged(EventArgs args) { base.OnTextChanged(args); if (caption != null) caption.Text = Text; }
        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            using (Pen frame = new Pen(frameColor))
            {
                args.Graphics.DrawRectangle(frame, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                args.Graphics.DrawRectangle(frame, 1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
            }
        }
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x84 || WindowState != FormWindowState.Normal) return;
            long packed = message.LParam.ToInt64();
            Point point = PointToClient(new Point((short)(packed & 0xFFFF), (short)((packed >> 16) & 0xFFFF)));
            bool left = point.X < 6, right = point.X >= ClientSize.Width - 6;
            bool top = point.Y < 6, bottom = point.Y >= ClientSize.Height - 6;
            int hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 1;
            message.Result = (IntPtr)hit;
        }
        protected override void Dispose(bool disposing) { if (disposing) captionArtwork.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class CaptionButton : Button
    {
        private readonly string action;
        private bool hover;
        internal Color Normal = Color.FromArgb(50, 50, 50);
        internal Color Hover = Color.FromArgb(80, 80, 80);
        internal Color Ink = Color.White;
        public CaptionButton(string name)
        {
            action = name; Name = "Window" + name; Size = new Size(46, 36); Margin = Padding.Empty;
            TabStop = false; FlatStyle = FlatStyle.Flat; AccessibleName = Texts.Get(name + "Window");
        }
        protected override void OnMouseEnter(EventArgs args) { base.OnMouseEnter(args); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(hover ? (action == "Close" ? Color.FromArgb(196, 43, 28) : Hover) : Normal);
            int x = Width / 2, y = Height / 2;
            using (Pen pen = new Pen(hover && action == "Close" ? Color.White : Ink))
            {
                if (action == "Minimize") args.Graphics.DrawLine(pen, x - 5, y + 3, x + 5, y + 3);
                else if (action == "Maximize") args.Graphics.DrawRectangle(pen, x - 4, y - 4, 8, 8);
                else { args.Graphics.DrawLine(pen, x - 4, y - 4, x + 4, y + 4); args.Graphics.DrawLine(pen, x + 4, y - 4, x - 4, y + 4); }
            }
        }
    }

    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        public DarkMenuColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color MenuItemSelected { get { return Color.FromArgb(70, 70, 70); } }
        public override Color MenuItemBorder { get { return Color.FromArgb(95, 95, 95); } }
        public override Color MenuBorder { get { return Color.FromArgb(70, 70, 70); } }
    }

    internal sealed class DpiButton : Button
    {
        private bool active;
        public bool IsActive { get { return active; } set { if (active != value) { active = value; Invalidate(); } } }
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(active ? Color.FromArgb(42, 126, 85) : BackColor);
            using (Pen border = new Pen(active ? Color.FromArgb(80, 164, 119) : Enabled ? Color.FromArgb(110, 110, 110) : Color.FromArgb(77, 77, 77)))
                args.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, active || Enabled ? ForeColor : Color.FromArgb(135, 135, 135), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && Enabled) ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }
    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(28, 28, 28);
        public static readonly Color Surface = Color.FromArgb(43, 43, 43);
        public static readonly Color Accent = Color.White;
        public static readonly Color Muted = Color.FromArgb(180, 180, 180);
        public static Button Button(string key, int width)
        {
            Button button = new DpiButton();
            button.Text = Texts.Get(key); button.Name = key; button.Width = width; button.Height = 40;
            button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Color.FromArgb(110, 110, 110);
            button.BackColor = Color.FromArgb(65, 65, 65); button.ForeColor = Color.White; button.Margin = new Padding(0, 0, 10, 0);
            button.Cursor = Cursors.Hand; button.UseVisualStyleBackColor = false;
            return button;
        }
        public static Label Label(string text, int size, Color color)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = color, Font = new Font("Segoe UI", size, FontStyle.Regular), BackColor = Color.Transparent };
        }
    }

    internal sealed class LogWindow : DarkWindow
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
            output = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BackColor = Color.FromArgb(13, 13, 13), ForeColor = Color.FromArgb(230, 230, 230), Font = new Font("Consolas", 10), BorderStyle = BorderStyle.None, DetectUrls = false };
            Content.Controls.Add(output); Content.Controls.Add(toolbar); Content.Controls.Add(hint);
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

    internal sealed class MainWindow : DarkWindow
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
        private bool recalibrating;
        private LogWindow logWindow;
        internal string StateKey { get; private set; }
        internal bool TrayVisible { get { return tray.Visible; } }

        public MainWindow(IEngine worker, IStartupManager startupManager, LogBuffer buffer, bool startAutomatically, bool hidden, System.Threading.EventWaitHandle request)
        {
            engine = worker; startup = startupManager; logs = buffer; autoStart = startAutomatically; launchHidden = hidden; showRequest = request;
            artwork = Assets.LoadIcon(); Icon = artwork;
            Text = Texts.Get("Title"); Font = new Font("Segoe UI", 10); BackColor = Theme.Background; ForeColor = Color.White;
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(642, 443); MinimumSize = new Size(642, 443); MaximumSize = new Size(880, 616);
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
            StartButton = Theme.Button("Start", 92);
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
            layout.Controls.Add(header, 0, 0); layout.Controls.Add(status, 0, 1); layout.Controls.Add(controls, 0, 2); layout.Controls.Add(startupInfo, 0, 3); layout.Controls.Add(startupControls, 0, 4); layout.Controls.Add(footer, 0, 5); Content.Controls.Add(layout);
            trayMenu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Color.White, Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) };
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
            recalibrating = force;
            try { engine.Start(force); } catch (Exception exception) { logs.Add(exception.ToString()); UpdateState("Failed"); ShowLogs(); }
        }
        private void StopEngine() { try { engine.Stop(); } catch (Exception exception) { ShowError(exception); } }
        private void UpdateState(string key)
        {
            StateKey = key; status.Text = Texts.Get(key);
            status.ForeColor = key == "Failed" ? Color.FromArgb(255, 151, 145) : Theme.Accent;
            StartButton.Enabled = !engine.IsRunning && !exiting; recalibrate.Enabled = StartButton.Enabled;
            StopButton.Enabled = engine.IsRunning && key != "Stopping" && !exiting;
            ((DpiButton)StartButton).IsActive = key == "Running" || (key == "Starting" && !recalibrating);
            ((DpiButton)recalibrate).IsActive = key == "Starting" && recalibrating;
            ((DpiButton)StopButton).IsActive = key == "Stopping";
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
                ((DpiButton)EnableButton).IsActive = enabled;
            }
            catch (Exception exception)
            {
                startupStatus.Text = Texts.Get("StartupUnknown"); logs.Add("[STARTUP] " + exception.Message);
                ((DpiButton)EnableButton).IsActive = false;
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
            if (logWindow == null || logWindow.IsDisposed)
            {
                logWindow = new LogWindow(logs, artwork);
                logWindow.FormClosed += delegate { ((DpiButton)LogsButton).IsActive = false; };
            }
            ((DpiButton)LogsButton).IsActive = true;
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
