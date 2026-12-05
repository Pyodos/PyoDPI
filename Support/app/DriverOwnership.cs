using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace DiscordDpiApp
{
    internal static class DriverOwnership
    {
        private static readonly string[] Names = { "WinDivert", "WinDivert14" };
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr OpenSCManager(string machine, string database, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr OpenService(IntPtr manager, string name, uint access);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DeleteService(IntPtr service);
        [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(IntPtr handle);
        internal static string ImagePath(string name)
        {
            object value = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + name, "ImagePath", null);
            if (value == null) return null;
            string path = Convert.ToString(value).Trim().Trim('"');
            if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path.Substring(4);
            if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), path.Substring(12));
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
        }
        private static bool Owns(string library, string image)
        {
            if (image == null) return false;
            foreach (string relative in new[] { @"x86\WinDivert32.sys", @"x86\WinDivert64.sys", @"x86_64\WinDivert64.sys" })
                if (String.Equals(Path.GetFullPath(Path.Combine(library, relative)), image, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public static void AssertCompatible(string library)
        {
            foreach (string name in Names)
            {
                string image = ImagePath(name);
                if (image != null && !Owns(library, image)) throw new InvalidOperationException("Another application owns " + name + ". Close its network tool before starting this engine. The foreign driver was not changed.");
            }
        }
        public static void Cleanup(string library)
        {
            foreach (string name in Names)
            {
                if (!Owns(library, ImagePath(name))) continue;
                try
                {
                    using (ServiceController controller = new ServiceController(name))
                    {
                        if (controller.Status != ServiceControllerStatus.Stopped)
                        {
                            controller.Stop(); controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                        }
                    }
                }
                catch (InvalidOperationException)
                {
                    // WinDivert can delete its registration as soon as the driver stops.
                    if (ImagePath(name) != null) throw;
                }
                if (!Owns(library, ImagePath(name))) continue;
                IntPtr manager = OpenSCManager(null, null, 1);
                if (manager == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    IntPtr service = OpenService(manager, name, 0x10000);
                    if (service == IntPtr.Zero)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 1060) throw new System.ComponentModel.Win32Exception(error);
                    }
                    else try { if (!DeleteService(service)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
                    finally { CloseServiceHandle(service); }
                }
                finally { CloseServiceHandle(manager); }
            }
        }
        internal static void CleanupPreviousLiveTest()
        {
            foreach (string processName in new[] { "goodbyedpi", "goodbyedpi-live" })
                foreach (Process process in Process.GetProcessesByName(processName)) { process.Dispose(); throw new InvalidOperationException("Close the existing packet worker before the live test."); }
            string prefix = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string name in Names)
            {
                string image = ImagePath(name);
                if (image == null || !image.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string relative = image.Substring(prefix.Length);
                if (!Regex.IsMatch(relative, @"^connection-hub-live-[a-f0-9]{32}\\engine\\[A-F0-9]{16}\\(?:x86_64|x86)\\WinDivert(?:32|64)\.sys$")) continue;
                Cleanup(Path.GetDirectoryName(Path.GetDirectoryName(image)));
            }
        }
    }
}
