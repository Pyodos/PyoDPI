using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DiscordDpiApp
{
    internal static class Assets
    {
        public static Stream Open(string name)
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DiscordDpi." + name);
            if (stream == null) throw new FileNotFoundException("An embedded application resource is missing: " + name);
            return stream;
        }

        public static Icon LoadIcon()
        {
            using (Stream stream = Open("Icon"))
            using (Icon icon = new Icon(stream, 32, 32)) return (Icon)icon.Clone();
        }

        public static Image LoadArtwork()
        {
            using (Stream stream = Open("Artwork"))
            using (Image image = Image.FromStream(stream)) return new Bitmap(image);
        }

        public static string DataRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PyoDPI"); }
        }

        /// <summary>Data folder used before the app was renamed to PyoDPI.</summary>
        public static string LegacyDataRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiscordDPI"); }
        }

        private static string ReadText(string name) { using (StreamReader reader = new StreamReader(Open(name), Encoding.UTF8)) return reader.ReadToEnd(); }

        internal static string EngineArchitecture { get { return Environment.Is64BitOperatingSystem ? "x86_64" : "x86"; } }

        /// <summary>Engine files of this Windows architecture and the SHA-256 values pinned when the EXE was built.</summary>
        internal static Dictionary<string, string> EngineFiles()
        {
            Dictionary<string, string> result = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> item in new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, string>>(ReadText("EngineHashes")))
                if (item.Key.StartsWith(EngineArchitecture + "/", StringComparison.Ordinal)) result.Add(item.Key.Replace('/', Path.DirectorySeparatorChar), item.Value);
            return result;
        }

        internal static bool EngineFileValid(string path, string expected)
        {
            try { using (SHA256 hash = SHA256.Create()) return File.Exists(path) && BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "") == expected; }
            catch (IOException) { return false; } // An antivirus that holds the file is handled like a missing file.
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Copies the verified engine files from <paramref name="package"/> (the engine folder next to the EXE) to a
        /// folder per engine version under <paramref name="root"/>. Files that are already correct need no source.
        /// </summary>
        public static string InstallEngine(string package, string root)
        {
            string version;
            using (SHA256 sha = SHA256.Create()) version = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(ReadText("EngineHashes")))).Replace("-", "").Substring(0, 16);
            string directory = Path.Combine(root, "engine", version);
            foreach (KeyValuePair<string, string> file in EngineFiles())
            {
                string target = Path.Combine(directory, file.Key), source = Path.Combine(package, file.Key);
                if (EngineFileValid(target, file.Value)) continue;
                if (!EngineFileValid(source, file.Value)) throw new InvalidDataException(String.Format(Texts.Get("EngineFilesMissing"), Path.GetFileName(file.Key)));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(source, target, true);
                if (!EngineFileValid(target, file.Value)) throw new InvalidDataException(String.Format(Texts.Get("EngineFilesMissing"), Path.GetFileName(file.Key)));
            }
            return directory;
        }

        /// <summary>Removes engine folders of earlier versions. Best effort: a loaded driver file stays until Windows releases it.</summary>
        public static void RemoveOldEngines(string current)
        {
            foreach (string directory in Directory.GetDirectories(Path.GetDirectoryName(current)))
            {
                if (directory == current || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(directory), "^[A-F0-9]{16}$")) continue;
                try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>Per-user preferences under HKCU\Software\PyoDPI; values saved before the rename are still read.</summary>
    internal static class UserSettings
    {
        private const string Key = @"HKEY_CURRENT_USER\Software\PyoDPI", LegacyKey = @"HKEY_CURRENT_USER\Software\DiscordDPI";
        public static object Read(string name)
        {
            try { return Microsoft.Win32.Registry.GetValue(Key, name, null) ?? Microsoft.Win32.Registry.GetValue(LegacyKey, name, null); }
            catch (Exception) { return null; }
        }
        public static void Write(string name, object value, Microsoft.Win32.RegistryValueKind kind)
        {
            try { Microsoft.Win32.Registry.SetValue(Key, name, value, kind); } catch (Exception) { }
        }
    }

    /// <summary>UI labels in Turkish ("tr") or English ("en"); English falls back to Turkish for a missing key.</summary>
    internal static class Texts
    {
        private static Dictionary<string, string> values;
        private static string language;
        /// <summary>The saved choice, otherwise Turkish on a Turkish Windows and English elsewhere. Setting it reloads the labels.</summary>
        public static string Language
        {
            get
            {
                if (language == null)
                {
                    string saved = UserSettings.Read("Language") as string;
                    language = saved == "tr" || saved == "en" ? saved : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
                }
                return language;
            }
            set { language = value; values = null; }
        }
        private static void Load(Dictionary<string, string> result, string resource)
        {
            using (StreamReader reader = new StreamReader(Assets.Open(resource), Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int equals = line.IndexOf('=');
                    if (equals > 0) result[line.Substring(0, equals)] = line.Substring(equals + 1).Replace("\\n", "\n");
                }
            }
        }
        public static string Get(string key)
        {
            if (values == null)
            {
                Dictionary<string, string> loaded = new Dictionary<string, string>(StringComparer.Ordinal);
                Load(loaded, "Labels");
                if (Language == "en") Load(loaded, "LabelsEn");
                values = loaded;
            }
            string value; return values.TryGetValue(key, out value) ? value : key;
        }
    }

    internal sealed class LogBuffer
    {
        private readonly List<string> lines = new List<string>();
        private readonly object gate = new object();
        private long revision;
        public event Action Changed;
        public void Add(string line)
        {
            if (String.IsNullOrEmpty(line)) return;
            lock (gate)
            {
                lines.Add(line.Length > 8192 ? line.Substring(0, 8192) : line);
                if (lines.Count > 2500) lines.RemoveRange(0, lines.Count - 2000);
                revision++;
            }
            Action changed = Changed;
            if (changed != null) changed();
        }
        public string Snapshot(out long version) { lock (gate) { version = revision; return String.Join(Environment.NewLine, lines); } }
        public void Clear() { lock (gate) { lines.Clear(); revision++; } Action changed = Changed; if (changed != null) changed(); }
    }
}
