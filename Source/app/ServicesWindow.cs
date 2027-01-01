using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DiscordDpiApp
{
    /// <summary>
    /// Palette after the Linear reference: a near-black surface ladder with hairline borders and one
    /// lavender accent kept for primary actions, selection and focus. The light theme mirrors the ladder.
    /// </summary>
    internal static class BoardColors
    {
        private static Color Hex(int value) { return Color.FromArgb(255, Color.FromArgb(value)); }
        internal static Color Background(bool dark) { return Hex(dark ? 0x08090a : 0xf4f5f6); }
        internal static Color Surface(bool dark) { return Hex(dark ? 0x101113 : 0xffffff); }
        internal static Color Raised(bool dark) { return Hex(dark ? 0x1b1c1f : 0xe9ebee); }
        internal static Color Hairline(bool dark) { return Hex(dark ? 0x23252a : 0xe0e2e6); }
        internal static Color HairlineStrong(bool dark) { return Hex(dark ? 0x34353b : 0xc7cad0); }
        internal static Color Ink(bool dark) { return Hex(dark ? 0xf7f8f8 : 0x101113); }
        internal static Color Muted(bool dark) { return Hex(dark ? 0x8a8f98 : 0x5a5e66); }
        internal static Color Faint(bool dark) { return Hex(dark ? 0x5d6168 : 0x9a9ea6); }
        internal static Color Accent(bool dark) { return Hex(0x5e6ad2); }
        internal static Color AccentHover(bool dark) { return Hex(dark ? 0x7480ec : 0x4e5ac4); }
        internal static Color Status(string key, bool dark)
        {
            switch (key)
            {
                case "Running": return Hex(dark ? 0x4cc38a : 0x1d7a46);
                case "Failed": return Hex(dark ? 0xf2726f : 0xc0392f);
                case "Degraded":
                case "PolicyUnknown":
                case "Starting":
                case "Stopping":
                case "Checking": return Hex(dark ? 0xe5b45a : 0x8a5a00);
                case "Covered": return Hex(dark ? 0x9aa3ff : 0x4e5ac4);
                default: return Muted(dark);
            }
        }
        internal static bool Transitional(string key) { return key == "Starting" || key == "Stopping" || key == "Checking"; }
    }

    internal static class BoardFonts
    {
        private static readonly HashSet<string> installed = Load();
        private static HashSet<string> Load()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (InstalledFontCollection fonts = new InstalledFontCollection()) foreach (FontFamily family in fonts.Families) names.Add(family.Name);
            return names;
        }
        private static string Pick(params string[] families) { foreach (string family in families) if (installed.Contains(family)) return family; return "Segoe UI"; }
        internal static readonly string Text = Pick("Segoe UI Variable Text", "Segoe UI");
        internal static readonly string Strong = Pick("Segoe UI Semibold", "Segoe UI");
        internal static readonly string Mono = Pick("Cascadia Mono", "Consolas");
        internal static Font Body(float size) { return new Font(Text, size, FontStyle.Regular); }
        internal static Font Title(float size) { return new Font(Strong, size, FontStyle.Regular); }
    }

    internal static class Shapes
    {
        internal static GraphicsPath Round(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (diameter <= 0) { path.AddRectangle(bounds); return path; }
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
        internal static Color ParentColor(Control control)
        {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
                if (parent.BackColor.A == 255) return parent.BackColor;
            return SystemColors.Control;
        }
    }

    /// <summary>A rounded surface with a hairline border; the lift step of the surface ladder.</summary>
    internal sealed class RoundedPanel : Panel
    {
        internal Color Border = Color.Gray;
        internal int Radius = 12;
        public RoundedPanel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true); }
        protected override void OnPaintBackground(PaintEventArgs args)
        {
            args.Graphics.Clear(Shapes.ParentColor(this));
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Shapes.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
            using (SolidBrush fill = new SolidBrush(BackColor))
            using (Pen pen = new Pen(Border))
            { args.Graphics.FillPath(fill, path); args.Graphics.DrawPath(pen, path); }
        }
    }

    internal enum ButtonKind { Primary, Secondary, Ghost, Nav }

    /// <summary>One button vocabulary for the whole board: hover, pressed, disabled and keyboard focus states.</summary>
    internal sealed class FlatButton : Button
    {
        private bool hover, pressed, selected, dark = true;
        private ButtonKind kind;
        public FlatButton(string text, ButtonKind buttonKind, int width)
        {
            kind = buttonKind; Text = text; Width = width; Height = kind == ButtonKind.Nav ? 32 : 36;
            Font = BoardFonts.Title(9.5f); Cursor = Cursors.Hand; Margin = new Padding(0, 0, 8, 0);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        internal ButtonKind Kind { get { return kind; } set { kind = value; Invalidate(); } }
        internal bool Selected { get { return selected; } set { if (selected != value) { selected = value; AccessibleDescription = value ? "selected" : null; Invalidate(); } } }
        internal void SetTheme(bool darkTheme) { dark = darkTheme; Invalidate(); }
        protected override void OnMouseEnter(EventArgs args) { base.OnMouseEnter(args); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); hover = pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs args) { base.OnMouseDown(args); pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs args) { base.OnMouseUp(args); pressed = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs args) { base.OnEnabledChanged(args); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Shapes.ParentColor(this));
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Color.Empty, border = Color.Empty, ink = BoardColors.Ink(dark);
            bool active = Enabled && (hover || pressed);
            switch (kind)
            {
                case ButtonKind.Primary:
                    fill = !Enabled ? BoardColors.Raised(dark) : active ? BoardColors.AccentHover(dark) : BoardColors.Accent(dark);
                    ink = Enabled ? Color.White : BoardColors.Faint(dark);
                    break;
                case ButtonKind.Secondary:
                    fill = active ? BoardColors.Raised(dark) : BoardColors.Surface(dark);
                    border = BoardColors.HairlineStrong(dark);
                    ink = Enabled ? BoardColors.Ink(dark) : BoardColors.Faint(dark);
                    break;
                case ButtonKind.Ghost:
                    if (active) fill = BoardColors.Raised(dark);
                    ink = Enabled ? BoardColors.Muted(dark) : BoardColors.Faint(dark);
                    if (active) ink = BoardColors.Ink(dark);
                    break;
                case ButtonKind.Nav:
                    if (selected) fill = BoardColors.Raised(dark); else if (active) fill = Color.FromArgb(dark ? 120 : 160, BoardColors.Raised(dark));
                    ink = selected || active ? BoardColors.Ink(dark) : BoardColors.Muted(dark);
                    break;
            }
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Shapes.Round(bounds, 8))
            {
                if (!fill.IsEmpty) using (SolidBrush brush = new SolidBrush(fill)) graphics.FillPath(brush, path);
                if (!border.IsEmpty) using (Pen pen = new Pen(border)) graphics.DrawPath(pen, path);
            }
            if (Focused && ShowFocusCues && Enabled)
                using (GraphicsPath ring = Shapes.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), 7))
                using (Pen focus = new Pen(Color.FromArgb(170, BoardColors.AccentHover(dark)), 2)) graphics.DrawPath(focus, ring);
            TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, ink, fill.IsEmpty ? Shapes.ParentColor(this) : fill,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>A pill switch for on/off settings; keyboard Space toggles it like any check box.</summary>
    internal sealed class ToggleSwitch : CheckBox
    {
        private bool dark = true;
        public ToggleSwitch()
        {
            Size = new Size(44, 24); Cursor = Cursors.Hand; Appearance = Appearance.Normal;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        internal void SetTheme(bool darkTheme) { dark = darkTheme; Invalidate(); }
        protected override void OnCheckedChanged(EventArgs args) { base.OnCheckedChanged(args); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs args) { base.OnEnabledChanged(args); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Shapes.ParentColor(this));
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color track = Checked ? BoardColors.Accent(dark) : BoardColors.HairlineStrong(dark);
            if (!Enabled) track = Color.FromArgb(90, track);
            using (GraphicsPath path = Shapes.Round(new RectangleF(1, 2, Width - 3, Height - 5), (Height - 5) / 2f))
            using (SolidBrush brush = new SolidBrush(track)) graphics.FillPath(brush, path);
            float knob = Height - 9, x = Checked ? Width - knob - 4 : 4;
            using (SolidBrush brush = new SolidBrush(Enabled ? Color.White : Color.FromArgb(200, Color.White))) graphics.FillEllipse(brush, x, 4, knob, knob);
            if (Focused && ShowFocusCues)
                using (GraphicsPath ring = Shapes.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 2), (Height - 2) / 2f))
                using (Pen focus = new Pen(Color.FromArgb(170, BoardColors.AccentHover(dark)), 1.5f)) graphics.DrawPath(focus, ring);
        }
    }

    /// <summary>
    /// A read-only log with a themed scrollbar: the native bar is clipped off and replaced by a gray pill
    /// on a track the color of the console. Lines wrap, so there is no horizontal bar.
    /// </summary>
    internal sealed class LogView : Panel
    {
        private const int Strip = 12, WM_VSCROLL = 0x115, EM_SETSCROLLPOS = 0x4DE, SB_VERT = 1;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct ScrollInfo { public int Size, Mask, Min, Max, Page, Position, TrackPosition; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr window, int bar, ref ScrollInfo info);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref Point lParam);
        private readonly Panel clip;
        internal readonly RichTextBox Box;
        private bool dark = true, hover, dragging;
        private int dragOffset;
        public LogView(Font font, string name)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            clip = new Panel();
            Box = new RichTextBox { ReadOnly = true, WordWrap = true, ScrollBars = RichTextBoxScrollBars.ForcedVertical, Font = font, BorderStyle = BorderStyle.None, DetectUrls = false, AccessibleName = name };
            clip.Controls.Add(Box); Controls.Add(clip);
            Box.VScroll += delegate { Invalidate(); };
            Box.TextChanged += delegate { Invalidate(); };
            Box.Resize += delegate { Invalidate(); };
        }
        internal void SetTheme(bool darkTheme, Color surface, Color ink)
        {
            dark = darkTheme; BackColor = clip.BackColor = Box.BackColor = surface; Box.ForeColor = ink; Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs args)
        {
            base.OnLayout(args);
            clip.Bounds = new Rectangle(0, 0, Math.Max(0, Width - Strip - 4), Height);
            Box.Bounds = new Rectangle(0, 0, clip.Width + SystemInformation.VerticalScrollBarWidth, Height); // The native bar sits outside the clip.
        }
        private bool Measure(out ScrollInfo info)
        {
            info = new ScrollInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(ScrollInfo)), Mask = 0x17 };
            return Box.IsHandleCreated && GetScrollInfo(Box.Handle, SB_VERT, ref info) && info.Page > 0 && info.Max - info.Min + 1 > info.Page;
        }
        private Rectangle Thumb(ScrollInfo info)
        {
            int range = info.Max - info.Min + 1, track = Height - 8;
            int height = Math.Max(28, track * info.Page / range);
            int position = dragging ? info.TrackPosition : info.Position;
            int top = 4 + (int)((long)(track - height) * (position - info.Min) / Math.Max(1, range - info.Page));
            return new Rectangle(Width - Strip, top, Strip, height);
        }
        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.Clear(BackColor);
            ScrollInfo info; if (!Measure(out info)) return;
            Rectangle thumb = Thumb(info);
            int width = hover || dragging ? 8 : 6;
            RectangleF pill = new RectangleF(thumb.X + (Strip - width) / 2f, thumb.Y, width, thumb.Height);
            Color color = hover || dragging ? (dark ? Color.FromArgb(0x70, 0x74, 0x7c) : Color.FromArgb(0x9a, 0x9e, 0xa6)) : (dark ? Color.FromArgb(0x4a, 0x4d, 0x55) : Color.FromArgb(0xc0, 0xc3, 0xca));
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Shapes.Round(pill, width / 2f)) using (SolidBrush brush = new SolidBrush(color)) args.Graphics.FillPath(brush, path);
        }
        private void ScrollTo(int position) { Point point = new Point(0, Math.Max(0, position)); SendMessage(Box.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref point); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs args)
        {
            base.OnMouseDown(args);
            ScrollInfo info; if (args.Button != MouseButtons.Left || !Measure(out info)) return;
            Rectangle thumb = Thumb(info);
            if (thumb.Contains(args.Location)) { dragging = true; dragOffset = args.Y - thumb.Y; Capture = true; }
            else if (args.X >= Width - Strip) SendMessage(Box.Handle, WM_VSCROLL, (IntPtr)(args.Y < thumb.Y ? 2 : 3), IntPtr.Zero); // Page up or down.
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs args)
        {
            base.OnMouseMove(args);
            ScrollInfo info;
            if (dragging && Measure(out info))
            {
                int range = info.Max - info.Min + 1, track = Height - 8, height = Thumb(info).Height;
                double fraction = Math.Max(0, Math.Min(1, (args.Y - dragOffset - 4) / (double)Math.Max(1, track - height)));
                ScrollTo(info.Min + (int)(fraction * (range - info.Page)));
                return;
            }
            bool over = args.X >= Width - Strip;
            if (over != hover) { hover = over; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs args) { base.OnMouseUp(args); dragging = false; Capture = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); if (!dragging) { hover = false; Invalidate(); } }
        protected override void OnMouseWheel(MouseEventArgs args)
        {
            base.OnMouseWheel(args);
            for (int step = 0; step < 3; step++) SendMessage(Box.Handle, WM_VSCROLL, (IntPtr)(args.Delta > 0 ? 0 : 1), IntPtr.Zero);
            Invalidate();
        }
    }

    /// <summary>Service state as a dot; running gets a soft ring and transitions breathe so progress is visible.</summary>
    internal sealed class StatusDot : Control
    {
        internal string Key = "Idle";
        internal bool Dark = true;
        internal int Phase;
        public StatusDot()
        {
            Size = new Size(18, 18); TabStop = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        }
        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Shapes.ParentColor(this));
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color color = BoardColors.Status(Key, Dark);
            float x = Width / 2f, y = Height / 2f, radius = Math.Min(Width, Height) / 2f - 1;
            int halo = Key == "Running" ? 70 : BoardColors.Transitional(Key) ? 40 + (int)(50 * Math.Abs(Math.Sin(Phase * 0.35))) : 0;
            if (halo > 0) using (SolidBrush ring = new SolidBrush(Color.FromArgb(halo, color))) graphics.FillEllipse(ring, x - radius, y - radius, radius * 2, radius * 2);
            using (SolidBrush dot = new SolidBrush(color)) graphics.FillEllipse(dot, x - 4, y - 4, 8, 8);
        }
    }

    /// <summary>A small status pill for the header: a dot plus a short fact (engine PID, driver owner).</summary>
    internal sealed class StatusChip : Control
    {
        internal Color Dot = Color.Gray;
        internal bool Dark = true;
        public StatusChip()
        {
            Height = 26; Font = BoardFonts.Body(9f); TabStop = false; Margin = new Padding(8, 0, 0, 0);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        internal void Show(string text, Color dot)
        {
            if (Text == text && Dot == dot) return;
            Text = text; Dot = dot; AccessibleName = text;
            Width = TextRenderer.MeasureText(text, Font).Width + 32; Invalidate();
        }
        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Shapes.ParentColor(this));
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Shapes.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), (Height - 1) / 2f))
            using (SolidBrush fill = new SolidBrush(BoardColors.Surface(Dark)))
            using (Pen border = new Pen(BoardColors.Hairline(Dark))) { graphics.FillPath(fill, path); graphics.DrawPath(border, path); }
            using (SolidBrush dot = new SolidBrush(Dot)) graphics.FillEllipse(dot, 11, Height / 2f - 3.5f, 7, 7);
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(23, 0, Width - 27, Height), BoardColors.Muted(Dark), BoardColors.Surface(Dark),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>The main tab control without its own headers; the board's top navigation selects pages.</summary>
    internal sealed class DarkTabs : TabControl
    {
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x1328 && !DesignMode) { message.Result = (IntPtr)1; return; } // TCM_ADJUSTRECT: pages fill the control.
            base.WndProc(ref message);
        }
    }

    /// <summary>One service: its quick-toggle row on Start and its live log on Console.</summary>
    internal sealed class ServicePanel : Panel
    {
        private readonly ServiceSession session;
        private readonly StatusDot dot;
        private readonly Label name;
        private readonly Label state;
        private readonly Label hint;
        private readonly Label consoleHint;
        private readonly RichTextBox output;
        private readonly LogView log;
        private readonly RoundedPanel logFrame;
        private readonly FlatButton pause;
        private readonly FlatButton clear;
        private readonly TableLayoutPanel row;
        private readonly Panel text;
        private readonly Panel toolbar;
        private bool dark = true;
        private long revision = -1;
        private bool paused;
        private bool covered;
        internal readonly string DisplayName;
        internal readonly RoundedPanel Card;
        internal readonly FlatButton StartButton;
        internal readonly FlatButton StopButton;
        internal readonly FlatButton CheckButton;
        internal string VisibleLog { get { return output.Text; } }
        public ServicePanel(ServiceSession service)
        {
            session = service; Dock = DockStyle.Fill;
            DisplayName = service.Definition.Id == "GeneralWeb" ? Texts.Get("GeneralWeb") : service.Definition.Id;
            string scope = Texts.Get(service.Definition.Id == "GeneralWeb" ? "GeneralScope" : service.Definition.Id == "Roblox" ? "RobloxScope" : "DiscordScope");

            Card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 10, 16, 4), Margin = new Padding(0, 0, 0, 12), AccessibleName = DisplayName };
            row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            dot = new StatusDot { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 0, 0) };
            text = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
            name = new Label { Text = DisplayName, Dock = DockStyle.Top, Height = 26, Font = BoardFonts.Title(12f), AutoEllipsis = true };
            state = new Label { Dock = DockStyle.Top, Height = 20, Font = BoardFonts.Title(9.5f), AutoEllipsis = true };
            hint = new Label { Text = scope, Dock = DockStyle.Fill, Font = BoardFonts.Body(9f), AutoEllipsis = true };
            text.Controls.Add(hint); text.Controls.Add(state); text.Controls.Add(name);
            CheckButton = new FlatButton(Texts.Get("CheckShort"), ButtonKind.Ghost, 96) { Anchor = AnchorStyles.Right, AccessibleName = DisplayName + " " + Texts.Get("CheckConnection") };
            StartButton = new FlatButton(Texts.Get("Start"), ButtonKind.Primary, 132) { Margin = Padding.Empty };
            StopButton = new FlatButton(Texts.Get("Stop"), ButtonKind.Secondary, 132) { Margin = Padding.Empty, AccessibleName = DisplayName + " " + Texts.Get("Stop") };
            FlowLayoutPanel toggle = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty, Padding = Padding.Empty };
            toggle.Controls.Add(StartButton); toggle.Controls.Add(StopButton);
            row.Controls.Add(dot, 0, 0); row.Controls.Add(text, 1, 0); row.Controls.Add(CheckButton, 2, 0); row.Controls.Add(toggle, 3, 0);
            Card.Controls.Add(row);

            toolbar = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(0, 0, 0, 12) };
            consoleHint = new Label { Text = scope, Dock = DockStyle.Fill, Font = BoardFonts.Body(9f), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            pause = new FlatButton(Texts.Get("Pause"), ButtonKind.Secondary, 136) { Dock = DockStyle.Right };
            clear = new FlatButton(Texts.Get("Clear"), ButtonKind.Ghost, 124) { Dock = DockStyle.Right };
            toolbar.Controls.Add(consoleHint); toolbar.Controls.Add(clear); toolbar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 }); toolbar.Controls.Add(pause);
            logFrame = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 4, 10), Radius = 10 };
            log = new LogView(new Font(BoardFonts.Mono, 9.5f), DisplayName + " live output") { Dock = DockStyle.Fill };
            output = log.Box;
            logFrame.Controls.Add(log);
            Controls.Add(logFrame); Controls.Add(toolbar);

            pause.Click += delegate { paused = !paused; pause.Text = Texts.Get(paused ? "Resume" : "Pause"); if (!paused) RefreshLog(); };
            clear.Click += delegate { session.Logs.Clear(); };
            StartButton.Click += delegate { Run(delegate { session.Start(false); }); };
            StopButton.Click += delegate { Run(delegate { session.Stop(); }); };
            CheckButton.Click += delegate { Run(delegate { session.Start(true); }); };
            session.StateChanged += OnState; OnState(session.StateKey);
        }
        private void Run(Action action) { try { action(); } catch (Exception exception) { session.Log(exception.Message); OnState(session.StateKey); } }
        internal string Badge { get { return covered ? "Covered" : session.StateKey == "Idle" ? "Stopped" : session.StateKey; } }
        private void OnState(string key)
        {
            string badge = Badge;
            dot.Key = badge; dot.Dark = dark; dot.Invalidate();
            string detail = covered ? Texts.Get("CoveredByGeneral") : key == "Running" ? Texts.Get(session.Definition.Id == "GeneralWeb" ? "GeneralReady" : "ServiceReady") : Texts.Get(key);
            bool explained = !covered && session.Detail != null;
            state.Text = Texts.Get("Board" + badge) + (explained ? "" : "  ·  " + detail);
            state.ForeColor = BoardColors.Status(badge, dark);
            hint.Text = explained ? session.Detail : consoleHint.Text;
            StartButton.Text = Texts.Get(covered ? "BoardCovered" : key == "Failed" ? "Retry" : "Start");
            StartButton.AccessibleName = DisplayName + " " + StartButton.Text;
            StartButton.Kind = covered ? ButtonKind.Secondary : ButtonKind.Primary;
            StartButton.Visible = covered || !session.IsRunning;
            StopButton.Visible = !covered && session.IsRunning;
            StartButton.Enabled = !covered && !session.IsRunning;
            StopButton.Enabled = !covered && session.IsRunning && key != "Stopping";
            CheckButton.Enabled = !covered && session.Desired && (key == "Running" || key == "Degraded");
        }
        internal void Animate(int phase) { if (BoardColors.Transitional(dot.Key)) { dot.Phase = phase; dot.Invalidate(); } }
        internal void SetTheme(bool darkTheme)
        {
            dark = darkTheme;
            BackColor = toolbar.BackColor = BoardColors.Background(dark);
            Card.BackColor = row.BackColor = text.BackColor = BoardColors.Surface(dark);
            Card.Border = logFrame.Border = BoardColors.Hairline(dark);
            logFrame.BackColor = BoardColors.Surface(dark);
            log.SetTheme(dark, BoardColors.Surface(dark), BoardColors.Ink(dark));
            name.ForeColor = BoardColors.Ink(dark);
            hint.ForeColor = consoleHint.ForeColor = BoardColors.Muted(dark);
            foreach (FlatButton button in new[] { StartButton, StopButton, CheckButton, pause, clear }) button.SetTheme(dark);
            Card.Invalidate(); logFrame.Invalidate();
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
            log.Invalidate();
        }
        protected override void Dispose(bool disposing) { if (disposing) session.StateChanged -= OnState; base.Dispose(disposing); }
    }

    internal sealed class ServicesWindow : DarkWindow
    {
        private readonly SharedEngineManager manager;
        private readonly IStartupManager startup;
        private readonly IStartupManager launch;
        private readonly bool inspectDriver;
        private readonly bool automatic;
        private readonly bool hidden;
        private readonly System.Threading.EventWaitHandle showRequest;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Timer timer;
        private readonly Icon icon;
        private readonly TableLayoutPanel root;
        private readonly Panel header;
        private readonly Panel divider;
        private readonly Label brand;
        private readonly FlatButton[] nav;
        private readonly FlatButton[] consoleNav;
        private readonly StatusChip engineChip;
        private readonly StatusChip driverChip;
        private readonly Panel consoleHost;
        private readonly List<Label> headings = new List<Label>();
        private readonly List<Label> notes = new List<Label>();
        private readonly List<Control> pages = new List<Control>();
        private readonly List<RoundedPanel> frames = new List<RoundedPanel>();
        private readonly List<Panel> settingRows = new List<Panel>();
        private readonly ToggleSwitch startupSwitch;
        private readonly ToggleSwitch launchSwitch;
        private readonly Label startupNote;
        private readonly Label launchNote;
        private readonly Label driverNote;
        private readonly FlatButton cleanDriver;
        private FlatButton[] languageButtons;
        private FlowLayoutPanel languagePicker;
        private readonly ToolStripMenuItem enableMenu;
        private readonly ToolStripMenuItem disableMenu;
        private string driverState = "None";
        private int driverTicks;
        private int phase;
        private bool refreshing;
        private bool exiting;
        private bool pendingDriverStop;
        internal readonly ToggleSwitch DarkTheme;
        internal readonly DarkTabs Tabs;
        internal readonly ServicePanel DiscordPanel;
        internal readonly ServicePanel RobloxPanel;
        internal readonly ServicePanel GeneralPanel;
        private ServicePanel[] Panels { get { return new[] { DiscordPanel, RobloxPanel, GeneralPanel }; } }

        public ServicesWindow(SharedEngineManager worker, IStartupManager startupManager, bool startAutomatically, bool launchHidden, System.Threading.EventWaitHandle request, IStartupManager launchManager = null, bool showDriver = false)
        {
            manager = worker; startup = startupManager; launch = launchManager; inspectDriver = showDriver;
            automatic = startAutomatically; hidden = launchHidden; showRequest = request;
            icon = Assets.LoadIcon(); Icon = icon; Text = Texts.Get("HubTitle"); Font = BoardFonts.Body(10f);
            if (hidden) { Opacity = 0; ShowInTaskbar = false; }
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(940, 700); MinimumSize = new Size(820, 600); StartPosition = FormStartPosition.CenterScreen;

            DiscordPanel = new ServicePanel(manager.Discord); RobloxPanel = new ServicePanel(manager.Roblox); GeneralPanel = new ServicePanel(manager.GeneralWeb);

            // Header: product name, the three top-level tabs, and live engine/driver facts.
            header = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 0, 20, 0) };
            FlowLayoutPanel left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(0, 14, 0, 0) };
            brand = new Label { Text = "PyoDPI", AutoSize = true, Font = BoardFonts.Title(13f), Margin = new Padding(0, 4, 22, 0) };
            left.Controls.Add(brand);
            nav = new FlatButton[3];
            string[] navKeys = { "NavStart", "NavConsole", "NavSettings" };
            for (int index = 0; index < 3; index++)
            {
                int page = index;
                nav[index] = new FlatButton(Texts.Get(navKeys[index]), ButtonKind.Nav, 96) { Margin = new Padding(0, 0, 4, 0) };
                nav[index].Click += delegate { Tabs.SelectedIndex = page; };
                left.Controls.Add(nav[index]);
            }
            FlowLayoutPanel right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 18, 0, 0) };
            driverChip = new StatusChip(); engineChip = new StatusChip();
            driverChip.Visible = inspectDriver;
            right.Controls.Add(driverChip); right.Controls.Add(engineChip);
            header.Controls.Add(right); header.Controls.Add(left);
            divider = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };

            Tabs = new DarkTabs { Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "Board pages" };
            Tabs.TabPages.Add(BuildStart()); Tabs.TabPages.Add(BuildConsole(out consoleHost, out consoleNav));
            Tabs.TabPages.Add(BuildSettings(out startupSwitch, out startupNote, out launchSwitch, out launchNote, out DarkTheme, out driverNote, out cleanDriver));
            Tabs.SelectedIndexChanged += delegate { SyncNav(); };

            root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(header, 0, 0); root.Controls.Add(divider, 0, 1); root.Controls.Add(Tabs, 0, 2);
            Content.Controls.Add(root);

            ShowConsole(0); Tabs.SelectedIndex = 0; SyncNav();
            DarkTheme.Checked = LoadDarkTheme();
            DarkTheme.CheckedChanged += delegate { ApplyTheme(); SaveDarkTheme(DarkTheme.Checked); };
            ApplyTheme();
            DiscordPanel.SetCovered(manager.GeneralCoverage); RobloxPanel.SetCovered(manager.GeneralCoverage);

            startupSwitch.CheckedChanged += delegate { if (!refreshing) ChangeStartup(startupSwitch.Checked); };
            launchSwitch.CheckedChanged += delegate { if (!refreshing) ChangeLaunch(launchSwitch.Checked); };
            cleanDriver.Click += delegate { CleanDriver(); };

            menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Color.White, Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) };
            menu.Items.Add(Texts.Get("Open"), null, delegate { Tabs.SelectedIndex = 0; RestoreWindow(); });
            menu.Items.Add("Discord", null, delegate { ShowConsole(0); RestoreWindow(); });
            menu.Items.Add("Roblox", null, delegate { ShowConsole(1); RestoreWindow(); });
            menu.Items.Add(Texts.Get("GeneralWeb"), null, delegate { ShowConsole(2); RestoreWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            enableMenu = new ToolStripMenuItem(Texts.Get("EnableStartup")); enableMenu.Click += delegate { ChangeStartup(true); };
            disableMenu = new ToolStripMenuItem(Texts.Get("DisableStartup")); disableMenu.Click += delegate { ChangeStartup(false); };
            menu.Items.Add(enableMenu); menu.Items.Add(disableMenu); menu.Opening += delegate { RefreshStartup(); };
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(Texts.Get("Exit"), null, delegate { ExitApplication(); });
            tray = new NotifyIcon { Icon = icon, Text = "PyoDPI", ContextMenuStrip = menu, Visible = true }; tray.DoubleClick += delegate { RestoreWindow(); };

            timer = new Timer { Interval = 200 };
            timer.Tick += delegate
            {
                try { manager.Poll(); } catch (Exception exception) { foreach (ServiceSession service in manager.Services) service.Log(exception.Message); }
                DiscordPanel.SetCovered(manager.GeneralCoverage); RobloxPanel.SetCovered(manager.GeneralCoverage);
                phase++;
                foreach (ServicePanel panel in Panels) { panel.RefreshLog(); panel.Animate(phase); }
                if (inspectDriver && driverTicks-- <= 0) { driverTicks = 10; RefreshDriver(); }
                RefreshHeader();
                if (pendingDriverStop && !manager.IsRunning) { pendingDriverStop = false; StopDriverNow(); }
                cleanDriver.Enabled = inspectDriver && !pendingDriverStop && (driverState == "Owned" || driverState == "Foreign" || driverState == "Unknown");
                if (showRequest != null && showRequest.WaitOne(0)) RestoreWindow();
                if (exiting && !manager.IsRunning) Close();
            }; timer.Start();
        }

        private Label Heading(string key)
        {
            Label label = new Label { Text = Texts.Get(key), Dock = DockStyle.Fill, Font = BoardFonts.Title(15f), TextAlign = ContentAlignment.BottomLeft, Margin = Padding.Empty };
            headings.Add(label); return label;
        }
        private Label Note(string text)
        {
            Label label = new Label { Text = text, Dock = DockStyle.Fill, Font = BoardFonts.Body(9.5f), TextAlign = ContentAlignment.TopLeft, AutoEllipsis = true, Margin = Padding.Empty };
            notes.Add(label); return label;
        }
        private TabPage Page(string key, Control body)
        {
            TabPage page = new TabPage(Texts.Get(key)) { Padding = new Padding(24, 18, 24, 24), UseVisualStyleBackColor = false };
            page.Controls.Add(body); pages.Add(page); return page;
        }

        private TabPage BuildStart()
        {
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            for (int index = 0; index < 3; index++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(Heading("StartHeading"), 0, 0);
            layout.Controls.Add(Note(Texts.Get("StartHint")), 0, 1);
            layout.Controls.Add(DiscordPanel.Card, 0, 2); layout.Controls.Add(RobloxPanel.Card, 0, 3); layout.Controls.Add(GeneralPanel.Card, 0, 4);
            pages.Add(layout);
            return Page("NavStart", layout);
        }

        private TabPage BuildConsole(out Panel host, out FlatButton[] selector)
        {
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FlowLayoutPanel tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 12) };
            selector = new FlatButton[3];
            for (int index = 0; index < 3; index++)
            {
                int service = index;
                selector[index] = new FlatButton(Panels[index].DisplayName, ButtonKind.Nav, 112) { Margin = new Padding(0, 0, 4, 0) };
                selector[index].Click += delegate { ShowConsole(service); };
                tabs.Controls.Add(selector[index]);
            }
            host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            foreach (ServicePanel panel in Panels) host.Controls.Add(panel);
            layout.Controls.Add(tabs, 0, 0); layout.Controls.Add(host, 0, 1);
            pages.Add(layout); pages.Add(tabs); pages.Add(host);
            return Page("NavConsole", layout);
        }

        private Panel SettingRow(string titleKey, Label note, Control control, bool last)
        {
            Panel row = new Panel { Dock = DockStyle.Top, Height = 76, Padding = new Padding(20, 14, 20, 14) };
            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            Label title = new Label { Text = Texts.Get(titleKey), Dock = DockStyle.Fill, Font = BoardFonts.Title(10.5f), TextAlign = ContentAlignment.BottomLeft, Margin = Padding.Empty, AutoEllipsis = true };
            headings.Add(title);
            note.Font = BoardFonts.Body(9f); note.TextAlign = ContentAlignment.TopLeft;
            control.Anchor = AnchorStyles.Right; control.Margin = new Padding(16, 0, 0, 0);
            grid.Controls.Add(title, 0, 0); grid.Controls.Add(note, 0, 1); grid.Controls.Add(control, 1, 0); grid.SetRowSpan(control, 2);
            row.Controls.Add(grid);
            if (!last) row.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, Tag = "rule" });
            settingRows.Add(row); pages.Add(grid);
            control.AccessibleName = title.Text;
            return row;
        }

        private TabPage BuildSettings(out ToggleSwitch startupToggle, out Label startupText, out ToggleSwitch launchToggle, out Label launchText, out ToggleSwitch themeToggle, out Label driverText, out FlatButton clean)
        {
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(Heading("SettingsHeading"), 0, 0);
            layout.Controls.Add(Note(Texts.Get("SettingsHint")), 0, 1);
            RoundedPanel frame = new RoundedPanel { Dock = DockStyle.Top, Height = 5 * 76 + 14, Padding = new Padding(1, 7, 1, 7), Margin = Padding.Empty };
            frames.Add(frame);
            startupToggle = new ToggleSwitch(); launchToggle = new ToggleSwitch(); themeToggle = new ToggleSwitch { Checked = true };
            startupText = Note(Texts.Get("SettingStartupHint")); launchText = Note(Texts.Get("SettingNoUacHint")); driverText = Note(Texts.Get("DriverNone"));
            clean = new FlatButton(Texts.Get("CleanDriver"), ButtonKind.Secondary, 168);
            clean.Enabled = inspectDriver;
            // Dock.Top stacks in reverse order of addition.
            frame.Controls.Add(SettingRow("SettingDriver", driverText, clean, true));
            languagePicker = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            languageButtons = new[] { new FlatButton("Türkçe", ButtonKind.Nav, 88) { Tag = "tr", Margin = new Padding(0, 0, 4, 0) }, new FlatButton("English", ButtonKind.Nav, 88) { Tag = "en", Margin = Padding.Empty } };
            foreach (FlatButton button in languageButtons)
            {
                FlatButton choice = button;
                choice.Selected = (string)choice.Tag == Texts.Language;
                choice.Click += delegate { ChangeLanguage((string)choice.Tag); };
                languagePicker.Controls.Add(choice);
            }
            frame.Controls.Add(SettingRow("SettingLanguage", Note(Texts.Get("SettingLanguageHint")), languagePicker, false));
            frame.Controls.Add(SettingRow("SettingTheme", Note(Texts.Get("SettingThemeHint")), themeToggle, false));
            frame.Controls.Add(SettingRow("SettingNoUac", launchText, launchToggle, false));
            frame.Controls.Add(SettingRow("SettingStartup", startupText, startupToggle, false));
            Panel holder = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            holder.Controls.Add(frame);
            layout.Controls.Add(holder, 0, 2);
            pages.Add(layout); pages.Add(holder);
            return Page("NavSettings", layout);
        }

        internal void ShowConsole(int index)
        {
            ServicePanel[] panels = Panels;
            for (int item = 0; item < panels.Length; item++) { panels[item].Visible = item == index; if (consoleNav != null) consoleNav[item].Selected = item == index; }
            panels[index].RefreshLog();
            if (Tabs != null && Tabs.TabCount == 3) Tabs.SelectedIndex = 1;
        }
        private void SyncNav() { for (int index = 0; index < nav.Length; index++) nav[index].Selected = Tabs.SelectedIndex == index; }

        private static bool LoadDarkTheme()
        {
            object value = UserSettings.Read("DarkTheme");
            return !(value is int) || (int)value != 0;
        }
        private void SaveDarkTheme(bool dark)
        {
            if (!inspectDriver) return; // Tests and previews never write user preferences.
            UserSettings.Write("DarkTheme", dark ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
        }
        private void ChangeLanguage(string code)
        {
            if (code == Texts.Language) return;
            foreach (FlatButton button in languageButtons) button.Selected = (string)button.Tag == code;
            if (!inspectDriver) return; // Tests and previews never write user preferences.
            UserSettings.Write("Language", code, Microsoft.Win32.RegistryValueKind.String);
            if (MessageBox.Show(this, Texts.Get("LanguageRestart"), Texts.Get("SettingLanguage"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Program.RestartRequested = true;
            ExitApplication();
        }

        private void ApplyTheme()
        {
            bool dark = DarkTheme.Checked;
            Color canvas = BoardColors.Background(dark), surface = BoardColors.Surface(dark), ink = BoardColors.Ink(dark), muted = BoardColors.Muted(dark), line = BoardColors.Hairline(dark);
            SetChrome(canvas, muted, BoardColors.Raised(dark), BoardColors.HairlineStrong(dark));
            BackColor = Content.BackColor = root.BackColor = header.BackColor = Tabs.BackColor = canvas;
            foreach (Control control in header.Controls) control.BackColor = canvas;
            divider.BackColor = line;
            brand.ForeColor = ink;
            foreach (Control page in pages) page.BackColor = canvas;
            foreach (Label heading in headings) heading.ForeColor = ink;
            foreach (Label note in notes) note.ForeColor = muted;
            foreach (RoundedPanel frame in frames) { frame.BackColor = surface; frame.Border = line; frame.Invalidate(); }
            foreach (Panel row in settingRows)
            {
                row.BackColor = surface;
                foreach (Control child in row.Controls) child.BackColor = (child.Tag as string) == "rule" ? line : surface;
            }
            foreach (FlatButton button in nav) button.SetTheme(dark);
            foreach (FlatButton button in consoleNav) button.SetTheme(dark);
            foreach (ToggleSwitch toggle in new[] { startupSwitch, launchSwitch, DarkTheme }) toggle.SetTheme(dark);
            cleanDriver.SetTheme(dark);
            languagePicker.BackColor = surface;
            foreach (FlatButton button in languageButtons) button.SetTheme(dark);
            engineChip.Dark = driverChip.Dark = dark;
            foreach (ServicePanel panel in Panels) panel.SetTheme(dark);
            RefreshHeader(); engineChip.Invalidate(); driverChip.Invalidate();
            Invalidate(true);
        }

        private void RefreshHeader()
        {
            bool dark = DarkTheme.Checked;
            if (manager.IsRunning)
                engineChip.Show(String.Format(Texts.Get(manager.GeneralCoverage ? "EngineGeneralChip" : "EngineChip"), manager.ProcessId), BoardColors.Status("Running", dark));
            else engineChip.Show(Texts.Get("EngineIdleChip"), BoardColors.Muted(dark));
            if (inspectDriver)
                driverChip.Show(Texts.Get("Driver" + driverState), driverState == "Foreign" || driverState == "Unknown" ? BoardColors.Status("Degraded", dark) : driverState == "Owned" ? BoardColors.Status("Running", dark) : BoardColors.Muted(dark));
        }

        protected override void OnShown(EventArgs args)
        {
            base.OnShown(args); RefreshStartup(); if (hidden) Hide();
            if (automatic) BeginInvoke((Action)delegate { try { manager.Discord.Start(false); } catch (Exception exception) { manager.Discord.Log(exception.Message); } });
        }
        private void RefreshStartup()
        {
            refreshing = true;
            try
            {
                try
                {
                    bool enabled = startup.IsEnabled();
                    startupSwitch.Checked = enabled; startupSwitch.Enabled = true; startupNote.Text = Texts.Get("SettingStartupHint");
                    enableMenu.Enabled = !enabled; disableMenu.Enabled = enabled;
                }
                catch (Exception exception) { startupSwitch.Enabled = false; startupNote.Text = Texts.Get("StartupUnknown"); manager.Discord.Log("[STARTUP] " + exception.Message); }
                if (launch == null) { launchSwitch.Checked = false; launchSwitch.Enabled = false; launchNote.Text = Texts.Get("SettingNoUacUnavailable"); return; }
                try { launchSwitch.Checked = launch.IsEnabled(); launchSwitch.Enabled = true; launchNote.Text = Texts.Get("SettingNoUacHint"); }
                catch (Exception exception) { launchSwitch.Enabled = false; manager.Discord.Log("[LAUNCH] " + exception.Message); }
            }
            finally { refreshing = false; }
        }
        private void ChangeStartup(bool enabled)
        {
            try { if (enabled) startup.Enable(); else startup.Disable(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStartup();
        }
        private void ChangeLaunch(bool enabled)
        {
            try { if (enabled) launch.Enable(); else launch.Disable(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            RefreshStartup();
        }
        private void RefreshDriver()
        {
            string foreign;
            try { driverState = DriverOwnership.Describe(out foreign); }
            catch (Exception) { driverState = "Unknown"; }
            driverNote.Text = Texts.Get("Driver" + driverState);
        }
        private void CleanDriver()
        {
            if (manager.IsRunning)
            {
                if (MessageBox.Show(this, Texts.Get("DriverStopServices"), Texts.Get("CleanDriver"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                pendingDriverStop = true; cleanDriver.Enabled = false; // The timer finishes once the engine has exited.
                manager.StopEngine(); // Services can be started again after the driver is closed.
                if (manager.IsRunning) return;
                pendingDriverStop = false;
            }
            StopDriverNow();
        }
        private void StopDriverNow()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> skipped = DriverOwnership.StopDrivers(false);
                bool confirmed = skipped.Count > 0 && MessageBox.Show(this, String.Format(Texts.Get("DriverForeignConfirm"), String.Join("\n", skipped.ToArray())), Texts.Get("CleanDriver"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                if (confirmed) DriverOwnership.StopDrivers(true);
                string foreign; string state = DriverOwnership.Describe(out foreign);
                MessageBox.Show(this, Texts.Get(state == "None" || state == "Registered" ? "DriverCleaned" : skipped.Count > 0 && !confirmed ? "DriverForeignKept" : "DriverStillLoaded"), Texts.Get("CleanDriver"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, Texts.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { Cursor = Cursors.Default; driverTicks = 0; }
        }
        internal void RestoreWindow() { Opacity = 1; ShowInTaskbar = true; Show(); WindowState = FormWindowState.Normal; Activate(); }
        internal void ExitApplication() { if (exiting) return; exiting = true; manager.Stop(); if (!manager.IsRunning) Close(); }
        protected override void OnResize(EventArgs args) { base.OnResize(args); if (WindowState == FormWindowState.Minimized) Hide(); }
        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (!exiting && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = true;
                DialogResult choice;
                Func<string> driver = null;
                if (inspectDriver) driver = delegate { string foreign; return DriverOwnership.Describe(out foreign); };
                bool requested = false, driversStopped = false;
                Func<bool> stopping = delegate
                {
                    if (!requested) { requested = true; manager.Stop(); } // The main timer keeps polling while the prompt is open.
                    if (manager.IsRunning) return false;
                    if (inspectDriver && !driversStopped) { driversStopped = true; try { DriverOwnership.StopDrivers(false); } catch (Exception exception) { manager.Discord.Log("[DRIVER] " + exception.Message); } }
                    return true;
                };
                tray.ContextMenuStrip = null; // The tray's Exit must not close this window under its open prompt.
                try { using (ClosePrompt prompt = new ClosePrompt(DarkTheme.Checked, driver, stopping)) choice = prompt.ShowDialog(this); }
                finally { tray.ContextMenuStrip = menu; }
                if (choice == DialogResult.No) Hide();
                else if (choice == DialogResult.Yes) ExitApplication();
                return;
            }
            manager.Stop(); base.OnFormClosing(args);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); tray.Visible = false; tray.Dispose(); menu.Dispose(); icon.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Asked on every close (X button, Alt+F4): exit the application or keep it in the tray. Escape cancels.
    /// Exit stops the engine and WinDivert first, shows the driver going from loaded (green) to closed (red),
    /// then closes one second later.
    /// </summary>
    internal sealed class ClosePrompt : Form
    {
        private const int TickMs = 200, CloseDelayTicks = 1000 / TickMs, TimeoutTicks = 15000 / TickMs;
        private readonly bool dark;
        private readonly Func<string> driverState;
        private readonly Func<bool> stopEngine;
        private readonly StatusDot dot;
        private readonly Label status;
        private readonly FlatButton tray;
        private readonly FlatButton exit;
        private readonly Timer timer = new Timer { Interval = TickMs };
        private int phase, closeAt = -1;
        internal string StatusKey { get { return dot.Key; } }
        internal FlatButton ExitButton { get { return exit; } }

        /// <param name="driver">Returns DriverOwnership.Describe's state; null hides the driver row.</param>
        /// <param name="stopping">Called each tick after exit is chosen; requests the stop and returns true once the engine has exited. Null exits at once.</param>
        public ClosePrompt(bool darkTheme, Func<string> driver = null, Func<bool> stopping = null)
        {
            dark = darkTheme; driverState = driver; stopEngine = stopping;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(460, driver == null ? 172 : 208); Padding = new Padding(24, 20, 24, 20);
            BackColor = BoardColors.Surface(dark); Text = Texts.Get("CloseTitle");
            Label title = new Label { Text = Texts.Get("CloseTitle"), Dock = DockStyle.Top, Height = 30, Font = BoardFonts.Title(12.5f), ForeColor = BoardColors.Ink(dark) };
            Label note = new Label { Text = Texts.Get("CloseQuestion"), Dock = DockStyle.Top, Height = 48, Font = BoardFonts.Body(9.5f), ForeColor = BoardColors.Muted(dark) };
            Panel row = new Panel { Dock = DockStyle.Top, Height = 30, Visible = driver != null, BackColor = BackColor };
            dot = new StatusDot { Dock = DockStyle.Left, Dark = dark, Key = "Idle" };
            status = new Label { Dock = DockStyle.Fill, Font = BoardFonts.Title(9.5f), TextAlign = ContentAlignment.MiddleLeft, ForeColor = BoardColors.Muted(dark), Padding = new Padding(4, 0, 0, 0) };
            row.Controls.Add(status); row.Controls.Add(dot);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty, BackColor = BackColor };
            tray = new FlatButton(Texts.Get("CloseToTray"), ButtonKind.Primary, 196) { Margin = Padding.Empty, DialogResult = DialogResult.No };
            exit = new FlatButton(Texts.Get("CloseExit"), ButtonKind.Secondary, 168) { Margin = new Padding(0, 0, 8, 0) };
            tray.SetTheme(dark); exit.SetTheme(dark);
            actions.Controls.Add(tray); actions.Controls.Add(exit);
            Controls.Add(actions); Controls.Add(row); Controls.Add(note); Controls.Add(title);
            AcceptButton = tray;
            exit.Click += delegate { BeginExit(); };
            KeyDown += delegate(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Escape && !timer.Enabled) { DialogResult = DialogResult.Cancel; Close(); } };
            Shown += delegate { tray.Focus(); };
            timer.Tick += delegate { Step(); };
            if (driver != null) ShowDriver(ReadDriver(), false);
        }
        private string ReadDriver() { try { return driverState(); } catch (Exception) { return "Unknown"; } }
        private void ShowDriver(string state, bool finished)
        {
            bool loaded = state == "Owned" || state == "Foreign";
            if (finished && state == "Owned") SetStatus("Degraded", Texts.Get("DriverOwned")); // Timed out: still loaded.
            else if (loaded) SetStatus("Running", Texts.Get("Driver" + state));
            else if (state == "Unknown") SetStatus("Idle", Texts.Get("DriverUnknown"));
            else SetStatus("Failed", Texts.Get("DriverClosed"));
        }
        private void SetStatus(string key, string text)
        {
            dot.Key = key; dot.Invalidate();
            // The dot carries the state; the full sentence stays available to screen readers.
            status.Text = "WinDivert"; status.ForeColor = BoardColors.Ink(dark);
            dot.AccessibleName = text; status.AccessibleName = text;
        }
        private void BeginExit()
        {
            if (stopEngine == null) { DialogResult = DialogResult.Yes; return; }
            tray.Enabled = exit.Enabled = false; exit.Text = Texts.Get("CloseExiting");
            if (driverState != null) SetStatus("Stopping", Texts.Get("DriverClosing"));
            timer.Start(); Step();
        }
        private void Step()
        {
            phase++; dot.Phase = phase; if (dot.Key == "Stopping") dot.Invalidate();
            if (closeAt >= 0) { if (phase >= closeAt) { timer.Stop(); DialogResult = DialogResult.Yes; } return; }
            bool timedOut = phase >= TimeoutTicks;
            if (!stopEngine() && !timedOut) return;
            string state = driverState == null ? "None" : ReadDriver();
            if (state == "Owned" && !timedOut) return; // Wait until Windows has unloaded this application's driver.
            if (driverState != null) ShowDriver(state, true);
            closeAt = phase + CloseDelayTicks;
        }
        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (timer.Enabled && DialogResult != DialogResult.Yes) { args.Cancel = true; return; } // Shutdown in progress.
            base.OnFormClosing(args);
        }
        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            using (Pen border = new Pen(BoardColors.HairlineStrong(dark))) args.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }
}
