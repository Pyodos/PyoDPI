using System;
using System.IO;

namespace DiscordDpiApp
{
    /// <summary>
    /// Keeps one copy of the application under Program Files. Only administrators can
    /// write there, so elevated scheduled tasks and the extracted engine cannot be
    /// swapped by an unelevated program.
    /// </summary>
    internal static class Installer
    {
        public static string Directory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PyoDPI"); }
        }

        /// <summary>Install folder used before the app was renamed to PyoDPI.</summary>
        public static string LegacyDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DiscordDPI"); }
        }

        public static string Executable { get { return Path.Combine(Directory, "PyoDPI.exe"); } }

        public static bool IsInstalledCopy(string executable)
        {
            return StartupManager.PathsEqual(executable, Executable);
        }

        /// <summary>True when the installed copy exists and has exactly the bytes of <paramref name="executable"/>.</summary>
        public static bool MatchesInstalled(string executable)
        {
            if (IsInstalledCopy(executable)) return true;
            try
            {
                FileInfo source = new FileInfo(executable), target = new FileInfo(Executable);
                if (!target.Exists || source.Length != target.Length) return false;
                byte[] first = File.ReadAllBytes(executable), second = File.ReadAllBytes(Executable);
                for (int index = 0; index < first.Length; index++) if (first[index] != second[index]) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Copies <paramref name="executable"/> into Program Files when it differs. Requires elevation.
        /// Returns false when the installed copy is in use and could not be replaced.
        /// </summary>
        public static bool Install(string executable)
        {
            if (MatchesInstalled(executable)) return true;
            System.IO.Directory.CreateDirectory(Directory);
            string temporary = Executable + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(executable, temporary, false);
                if (File.Exists(Executable)) File.Replace(temporary, Executable, null);
                else File.Move(temporary, Executable);
                return true;
            }
            catch (IOException) { return false; } // A running installed copy keeps its file locked.
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
