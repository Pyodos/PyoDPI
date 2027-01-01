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

    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(28, 28, 28);
        public static readonly Color Surface = Color.FromArgb(43, 43, 43);
    }
}
