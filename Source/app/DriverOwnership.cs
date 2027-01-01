using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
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
        [DllImport("psapi.dll", SetLastError = true)] private static extern bool EnumDeviceDrivers([Out] IntPtr[] drivers, uint size, out uint needed);
        [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetDeviceDriverFileName(IntPtr driver, System.Text.StringBuilder name, uint size);
        internal static string ImagePath(string name)
        {
            object value = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + name, "ImagePath", null);
            return value == null ? null : NormalizeDriverPath(Convert.ToString(value));
        }
        /// <summary>Converts kernel path forms (\??\C:\..., \SystemRoot\...) to a full Win32 path; other forms are returned unchanged.</summary>
        internal static string NormalizeDriverPath(string raw)
        {
            string path = raw.Trim().Trim('"');
            if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path.Substring(4);
            if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), path.Substring(12));
            path = Environment.ExpandEnvironmentVariables(path);
            try { return Path.IsPathRooted(path) && path.Length > 2 && path[1] == ':' ? Path.GetFullPath(path) : path; }
            catch (ArgumentException) { return path; }
            catch (NotSupportedException) { return path; }
        }

        /// <summary>Paths this application ships drivers from: the installed copy, extracted engines and the package next to the EXE.</summary>
        internal static bool BelongsToApplication(string path, string[] roots)
        {
            if (String.IsNullOrEmpty(path)) return false;
            foreach (string root in roots)
            {
                string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static string[] ApplicationRoots()
        {
            return new[] { Installer.Directory, Assets.DataRoot, Installer.LegacyDirectory, Assets.LegacyDataRoot, Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) };
        }

        /// <summary>Kernel modules whose file name is WinDivert32.sys or WinDivert64.sys, as currently loaded by Windows.</summary>
        internal static List<string> LoadedDrivers()
        {
            List<string> result = new List<string>();
            uint needed;
            if (!EnumDeviceDrivers(null, 0, out needed) || needed == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            IntPtr[] drivers = new IntPtr[needed / (uint)IntPtr.Size + 16];
            if (!EnumDeviceDrivers(drivers, (uint)(drivers.Length * IntPtr.Size), out needed)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            int count = Math.Min(drivers.Length, (int)(needed / (uint)IntPtr.Size));
            System.Text.StringBuilder name = new System.Text.StringBuilder(1024);
            for (int index = 0; index < count; index++)
            {
                name.Length = 0;
                if (GetDeviceDriverFileName(drivers[index], name, (uint)name.Capacity) == 0) continue;
                string file = Path.GetFileName(name.ToString());
                if (String.Equals(file, "WinDivert64.sys", StringComparison.OrdinalIgnoreCase) || String.Equals(file, "WinDivert32.sys", StringComparison.OrdinalIgnoreCase))
                    result.Add(NormalizeDriverPath(name.ToString()));
            }
            return result;
        }

        /// <summary>Live driver state: "None", "Registered" (service exists but not loaded), "Owned" or "Foreign" (loaded).</summary>
        internal static string Describe(out string foreignPath)
        {
            string[] roots = ApplicationRoots();
            foreignPath = null;
            List<string> loaded = LoadedDrivers();
            foreach (string path in loaded) if (!BelongsToApplication(path, roots)) { foreignPath = path; return "Foreign"; }
            if (loaded.Count > 0) return "Owned";
            foreach (string name in Names) if (ImagePath(name) != null) return "Registered";
            return "None";
        }

        /// <summary>
        /// Stops this application's leftover packet workers and stops loaded WinDivert services without
        /// unregistering them; deleting a registration is left to WinDivert_Clear.bat.
        /// Services of other programs are only touched when <paramref name="includeForeign"/> is true.
        /// Returns the foreign services that were skipped.
        /// </summary>
        internal static List<string> StopDrivers(bool includeForeign)
        {
            string[] roots = ApplicationRoots();
            foreach (string processName in new[] { "goodbyedpi", "goodbyedpi-live" })
                foreach (Process process in Process.GetProcessesByName(processName))
                    using (process)
                    {
                        string path = null;
                        try { path = process.MainModule.FileName; } catch (Exception) { }
                        if (!BelongsToApplication(path, roots)) continue;
                        try { process.Kill(); process.WaitForExit(5000); } catch (InvalidOperationException) { } // Already exited.
                    }
            List<string> skipped = new List<string>();
            foreach (string name in Names)
            {
                string image = ImagePath(name);
                if (image == null) continue;
                if (!includeForeign && !BelongsToApplication(image, roots)) { skipped.Add(name + ": " + image); continue; }
                try { StopService(name); } catch (InvalidOperationException) { } // Still in use; the caller reports what stays loaded.
            }
            return skipped;
        }
        private static bool Owns(string library, string image)
        {
            if (image == null) return false;
            foreach (string relative in new[] { @"x86\WinDivert32.sys", @"x86\WinDivert64.sys", @"x86_64\WinDivert64.sys" })
                if (String.Equals(Path.GetFullPath(Path.Combine(library, relative)), image, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        /// <summary>
        /// Clears registrations that would make WinDivert open the wrong driver file: one left by an earlier version of
        /// this application, or one whose file no longer exists. A usable driver of another program is never changed.
        /// </summary>
        public static void Prepare(string library)
        {
            foreach (string name in Names)
            {
                string image = ImagePath(name);
                if (image == null || Owns(library, image)) continue;
                if (!CanReplace(image, ApplicationRoots(), File.Exists(image), LoadedDrivers())) throw new InvalidOperationException(String.Format(Texts.Get("DriverInUse"), image));
                StopAndDelete(name, null);
            }
        }
        internal static bool CanReplace(string image, string[] roots, bool exists, List<string> loaded)
        {
            if (BelongsToApplication(image, roots)) return true;
            return !exists && !loaded.Exists(delegate(string path) { return String.Equals(path, image, StringComparison.OrdinalIgnoreCase); });
        }
        public static void Cleanup(string library)
        {
            foreach (string name in Names)
            {
                if (!Owns(library, ImagePath(name))) continue;
                StopAndDelete(name, library);
            }
        }
        private static void StopService(string name)
        {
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
            catch (System.ServiceProcess.TimeoutException) { } // Still in use: it unloads when its last handle closes.
        }
        private static void StopAndDelete(string name, string library)
        {
            StopService(name);
            string image = ImagePath(name);
            if (image == null || (library != null && !Owns(library, image))) return;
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
                else try { if (!DeleteService(service) && Marshal.GetLastWin32Error() != 1072) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
                finally { CloseServiceHandle(service); }
            }
            finally { CloseServiceHandle(manager); }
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
