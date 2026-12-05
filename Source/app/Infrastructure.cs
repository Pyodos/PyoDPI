using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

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

        public static string ExtractEngine(string root)
        {
            byte[] payload;
            using (Stream stream = Open("Payload"))
            using (MemoryStream memory = new MemoryStream()) { stream.CopyTo(memory); payload = memory.ToArray(); }
            string hash;
            using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").Substring(0, 16);
            string directory = Path.Combine(root, "engine", hash);
            string prefix = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(directory);
            using (MemoryStream memory = new MemoryStream(payload))
            using (ZipArchive archive = new ZipArchive(memory, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(directory, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("An engine resource path is invalid.");
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    byte[] contents;
                    using (Stream input = entry.Open())
                    using (MemoryStream output = new MemoryStream()) { input.CopyTo(output); contents = output.ToArray(); }
                    if (File.Exists(target) && EqualBytes(File.ReadAllBytes(target), contents)) continue;
                    string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try { File.WriteAllBytes(temporary, contents); File.Copy(temporary, target, true); }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
            }
            return directory;
        }

        public static string ReadPayloadText(string entryName)
        {
            using (Stream stream = Open("Payload"))
            using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipArchiveEntry entry = archive.GetEntry(entryName);
                if (entry == null) throw new FileNotFoundException("An embedded engine resource is missing: " + entryName);
                using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private static bool EqualBytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++) if (first[index] != second[index]) return false;
            return true;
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

    internal interface IEngine : IDisposable
    {
        event Action<string> StateChanged;
        bool IsRunning { get; }
        void Start(bool recalibrate);
        void Stop();
        void Poll();
    }

    internal sealed class Engine : IEngine
    {
        private readonly string engineDirectory;
        private readonly string dataDirectory;
        private readonly LogBuffer logs;
        private Process process;
        private EventWaitHandle stop;
        private EventWaitHandle ready;
        private bool reportedReady;
        private bool stopping;
        public event Action<string> StateChanged;
        public Engine(string directory, string data, LogBuffer buffer) { engineDirectory = directory; dataDirectory = data; logs = buffer; }
        public bool IsRunning { get { return process != null; } }
        private void State(string value) { Action<string> handler = StateChanged; if (handler != null) handler(value); }
        internal static string Quote(string value)
        {
            StringBuilder result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char character in value)
            {
                if (character == '\\') { slashes++; continue; }
                if (character == '"') { result.Append('\\', slashes * 2 + 1); result.Append('"'); }
                else { result.Append('\\', slashes); result.Append(character); }
                slashes = 0;
            }
            result.Append('\\', slashes * 2); result.Append('"'); return result.ToString();
        }
        public void Start(bool recalibrate)
        {
            if (IsRunning) return;
            Directory.CreateDirectory(dataDirectory);
            string token = Guid.NewGuid().ToString("N");
            string stopName = "Local\\DiscordDpiGuiStop-" + token;
            string readyName = "Local\\DiscordDpiGuiReady-" + token;
            stop = new EventWaitHandle(false, EventResetMode.ManualReset, stopName);
            ready = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
            string arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + Quote(Path.Combine(engineDirectory, "discord_smart.ps1")) +
                " -GuiMode -ExternalStopEventName " + Quote(stopName) + " -ExternalReadyEventName " + Quote(readyName) +
                " -OwnerProcessId " + Process.GetCurrentProcess().Id + " -DataDirectory " + Quote(dataDirectory) + (recalibrate ? " -ForceRecalibrate" : "");
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe"), arguments);
            start.WorkingDirectory = engineDirectory;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
            // Keep Windows PowerShell modules independent of a caller's PowerShell 7 environment.
            start.EnvironmentVariables["PSModulePath"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\Modules") + ";" +
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsPowerShell\\Modules");
            Process worker = new Process();
            worker.StartInfo = start;
            worker.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args) { logs.Add(args.Data); };
            worker.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args) { if (args.Data != null) logs.Add("[ERROR] " + args.Data); };
            try
            {
                if (!worker.Start()) throw new InvalidOperationException("The engine process could not be started.");
                process = worker;
                reportedReady = false; stopping = false;
                worker.BeginOutputReadLine(); worker.BeginErrorReadLine();
                State("Starting");
            }
            catch { if (stop != null) stop.Set(); worker.Dispose(); process = null; CloseEvents(); throw; }
        }
        public void Stop() { if (process == null || stopping) return; stopping = true; stop.Set(); State("Stopping"); }
        public void Poll()
        {
            if (process == null) return;
            if (process.HasExited)
            {
                int exit = process.ExitCode;
                // Drain redirected streams before reporting completion.
                process.WaitForExit(); process.Dispose(); process = null; CloseEvents();
                State(exit == 0 ? "Stopped" : "Failed");
                return;
            }
            if (!stopping && !reportedReady && ready.WaitOne(0)) { reportedReady = true; State("Running"); }
        }
        private void CloseEvents() { if (stop != null) { stop.Dispose(); stop = null; } if (ready != null) { ready.Dispose(); ready = null; } }
        public void Dispose()
        {
            if (process != null)
            {
                Stop();
                // The worker also watches its owner's PID and cleans up after an unexpected exit.
                process.Dispose(); process = null;
            }
            CloseEvents();
        }
    }
}
