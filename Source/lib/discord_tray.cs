using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DiscordSmart
{
    public sealed class TrayContext : ApplicationContext
    {
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();

        private readonly Process owner;
        private readonly IntPtr terminal;
        private readonly EventWaitHandle stop;
        private readonly EventWaitHandle lifetime;
        private readonly NotifyIcon icon;
        private readonly Icon trayIcon;
        private readonly ContextMenuStrip menu;
        private readonly System.Windows.Forms.Timer timer;
        private bool closing;
        private bool disposed;

        public TrayContext(int ownerId, IntPtr window, string stopName, string readyName, string[] labels, string iconPath)
        {
            if (labels == null || labels.Length < 2)
                throw new ArgumentException("Two tray menu labels are required.");
            owner = Process.GetProcessById(ownerId);
            terminal = window;
            if (owner.HasExited || !IsWindow(terminal))
                throw new InvalidOperationException("The terminal is no longer available.");
            stop = EventWaitHandle.OpenExisting(stopName);
            lifetime = EventWaitHandle.OpenExisting(readyName);
            menu = new ContextMenuStrip();
            menu.Items.Add(labels[0], null, delegate { RestoreTerminal(); });
            menu.Items.Add(labels[1], null, delegate { RequestClose(); });
            trayIcon = new Icon(iconPath, SystemInformation.SmallIconSize);
            icon = new NotifyIcon();
            icon.Icon = trayIcon;
            icon.Text = "Discord Smart Bypass";
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate { RestoreTerminal(); };
            icon.Visible = true;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 150;
            timer.Tick += delegate { PollWindow(); };
            timer.Start();
            lifetime.Set();
        }

        public void RestoreTerminal()
        {
            if (!IsWindow(terminal)) return;
            ShowWindow(terminal, 9);
            SetForegroundWindow(terminal);
        }

        public void RequestClose()
        {
            if (closing) return;
            closing = true;
            menu.Items[1].Enabled = false;
            // Keep the icon alive until the owner completes its normal cleanup.
            stop.Set();
            RestoreTerminal();
        }

        public void PollWindow()
        {
            if (owner.HasExited || !IsWindow(terminal) || !lifetime.WaitOne(0))
            {
                ExitThread();
                return;
            }
            if (!closing && IsWindowVisible(terminal) && IsIconic(terminal))
                ShowWindow(terminal, 0);
        }

        protected override void ExitThreadCore()
        {
            Dispose();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                timer.Stop();
                timer.Dispose();
                // A helper failure must never leave the terminal inaccessible.
                if (!owner.HasExited && IsWindow(terminal) && !IsWindowVisible(terminal))
                    RestoreTerminal();
                icon.Visible = false;
                icon.Dispose();
                trayIcon.Dispose();
                menu.Dispose();
                stop.Dispose();
                lifetime.Dispose();
                owner.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
