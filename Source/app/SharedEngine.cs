using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DiscordDpiApp
{
    internal sealed class ServiceDefinition
    {
        public readonly string Id;
        public readonly string[] Domains;
        public readonly string[] Endpoints;
        public ServiceDefinition(string id, string[] domains, string[] endpoints) { Id = id; Domains = domains; Endpoints = endpoints; }
        public static readonly ServiceDefinition Discord = new ServiceDefinition("Discord", new[] {
            "discord.com", "discordapp.com", "discord.gg", "discord.media", "discordapp.net", "discordcdn.com",
            "discord-attachments-uploads-prd.storage.googleapis.com"
        }, new[] { "https://discord.com/api/v10/gateway", "https://cdn.discordapp.com/", "https://updates.discord.com/" });
        public static readonly ServiceDefinition Roblox = new ServiceDefinition("Roblox", new[] {
            "roblox.com", "rbxcdn.com", "cdn.arkoselabs.com", "roblox-api.arkoselabs.com"
        }, new[] { "https://www.roblox.com/", "https://clientsettingscdn.roblox.com/", "https://setup.rbxcdn.com/" });
        public static readonly ServiceDefinition GeneralWeb = new ServiceDefinition("GeneralWeb", new string[0], new[] { "https://example.com/", "https://www.wikipedia.org/", "https://www.microsoft.com/" });
    }

    /// <summary>
    /// Engine settings that act only on the selected domains. No single setting works on every network: the fixed TTL
    /// values depend on the distance to the provider's DPI box, presets 6 and 7 do not use the TTL at all.
    /// </summary>
    internal static class Strategies
    {
        internal static readonly string[] Names = { "Preset5_TTL5", "Preset5_NoTTL", "Preset6", "Preset7", "TTL5_Only", "Preset5_TTL3", "TTL3_Only", "P5_FragSNI_TTL5" };
        internal static readonly string[] Arguments = { "-5 --set-ttl 5", "-5", "-6", "-7", "--set-ttl 5", "-5 --set-ttl 3", "--set-ttl 3", "-5 --frag-by-sni --set-ttl 5" };

        /// <summary>Index of a setting saved on this PC; 0 (the default) for a missing, foreign or modified record.</summary>
        internal static int Parse(string saved, string binding)
        {
            try
            {
                Dictionary<string, object> record = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(saved);
                object schema, machine, name, arguments;
                if (!record.TryGetValue("schema_version", out schema) || Convert.ToInt32(schema) != 3 || !record.TryGetValue("machine_binding", out machine) || Convert.ToString(machine) != binding ||
                    !record.TryGetValue("best_strategy", out name) || !record.TryGetValue("best_args", out arguments)) return 0;
                int index = Array.IndexOf(Names, Convert.ToString(name));
                return index >= 0 && Arguments[index] == Convert.ToString(arguments) ? index : 0;
            }
            catch (Exception) { return 0; }
        }
        internal static string Serialize(int index, string binding)
        {
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Dictionary<string, object> {
                { "schema_version", 3 }, { "machine_binding", binding }, { "best_strategy", Names[index] }, { "best_args", Arguments[index] },
                { "calibrated_at", DateTime.Now.ToString("o", CultureInfo.InvariantCulture) } });
        }
        internal static string MachineBinding()
        {
            string identity;
            try { identity = Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null)); }
            catch (Exception) { identity = null; }
            if (String.IsNullOrEmpty(identity)) identity = Environment.MachineName;
            using (SHA256 hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes("DiscordSmartBypass|" + identity))).Replace("-", "").ToLowerInvariant();
        }
    }

    /// <summary>Turns engine output and start errors into text a user can act on.</summary>
    internal static class EngineMessages
    {
        // The start banner repeats the command line as some 20 settings ("Fake requests, ...") that read like errors.
        private static readonly string[] Banner = { "https://", "Block passive:", "Block QUIC", "Fragment ", "Native fragmentation (", "Fragments sending", "hoSt:", "Host no space:", "Additional space:", "Mix Host:",
            "HTTP AllPorts:", "HTTP Persistent", "DNS redirect:", "DNSv6 redirect:", "Allow missing SNI:", "Fake requests, ", "Max payload size:", "Opening filter" };
        internal static bool IsBanner(string line) { foreach (string prefix in Banner) if (line.StartsWith(prefix, StringComparison.Ordinal)) return true; return false; }

        /// <summary>The reason behind "Error opening filter: CODE ...", or null for any other line.</summary>
        internal static string FilterError(string line)
        {
            const string prefix = "Error opening filter: ";
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) return null;
            return Describe(line.Substring(prefix.Length).Split(' ')[0]);
        }
        internal static string Describe(string code)
        {
            string key = "EngineError" + code, text = Texts.Get(key);
            return text == key ? String.Format(Texts.Get("EngineErrorOther"), code) : text;
        }
    }

    internal interface IRuntimeBackend : IDisposable
    {
        event Action<string> Output;
        bool IsRunning { get; }
        int ProcessId { get; }
        long AcknowledgedRevision { get; }
        /// <summary>Setting used by the next engine start.</summary>
        int Strategy { get; set; }
        void SaveStrategy();
        void Apply(long revision, string[] domains, bool general);
        void Poll();
        void Stop();
    }

    internal sealed class NativeRuntimeBackend : IRuntimeBackend
    {
        private readonly string engineDirectory;
        private readonly string strategyFile;
        private readonly string policyPath;
        private volatile string failure;
        private Process process;
        private volatile bool stopping;
        private bool startedWorker;
        private DateTime stopDeadline;
        public event Action<string> Output;
        public bool IsRunning { get { return process != null; } }
        public int ProcessId { get { return process == null ? 0 : process.Id; } }
        public long AcknowledgedRevision { get; private set; }
        public NativeRuntimeBackend(string directory, string data)
        {
            engineDirectory = directory;
            Directory.CreateDirectory(data);
            strategyFile = Path.Combine(data, "discord_strategy.json");
            string binaries = Path.Combine(directory, Assets.EngineArchitecture);
            // A Windows shutdown ends the app before it can delete these; earlier versions kept them in the data folder.
            foreach (string folder in new[] { binaries, data })
                foreach (string stale in Directory.GetFiles(folder, "session-*.live.txt*")) try { File.Delete(stale); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            policyPath = Path.Combine(binaries, "session-" + Guid.NewGuid().ToString("N") + ".live.txt");
            try { if (File.Exists(strategyFile)) Strategy = Strategies.Parse(File.ReadAllText(strategyFile), Strategies.MachineBinding()); }
            catch (IOException) { } // Unreadable: start with the default and search again.
        }
        public int Strategy { get; set; }
        public void SaveStrategy()
        {
            try { File.WriteAllText(strategyFile, Strategies.Serialize(Strategy, Strategies.MachineBinding()), new UTF8Encoding(false)); }
            catch (Exception exception) { Log("The working setting could not be saved: " + exception.Message); }
        }
        private void Log(string line) { Action<string> handler = Output; if (!String.IsNullOrEmpty(line) && handler != null) handler(line); }
        private void EngineLine(string line)
        {
            if (String.IsNullOrEmpty(line) || EngineMessages.IsBanner(line)) return;
            string reason = EngineMessages.FilterError(line);
            if (reason != null) failure = reason;
            Log(line);
        }
        public void Apply(long revision, string[] domains, bool general)
        {
            if (stopping) throw new InvalidOperationException("The shared engine is shutting down.");
            StringBuilder policy = new StringBuilder("revision=" + revision.ToString(CultureInfo.InvariantCulture) + " owner=" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + " scope=" + (general ? "1" : "0") + "\n");
            foreach (string domain in domains) policy.Append(domain).Append('\n');
            string temporary = policyPath + ".tmp";
            File.WriteAllText(temporary, policy.ToString(), new UTF8Encoding(false));
            if (File.Exists(policyPath)) File.Replace(temporary, policyPath, null); else File.Move(temporary, policyPath);
            if (process != null) return;
            if (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") == "ARM64" || Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") == "ARM64")
                throw new PlatformNotSupportedException(Texts.Get("EngineErrorArm"));
            // One packet worker owns all service rules; do not run beside a legacy instance.
            foreach (Process other in Process.GetProcessesByName("goodbyedpi")) { other.Dispose(); throw new InvalidOperationException(Texts.Get("OtherGoodbyeDpi")); }
            foreach (Process other in Process.GetProcessesByName("goodbyedpi-live")) { other.Dispose(); throw new InvalidOperationException(Texts.Get("OtherEngine")); }
            DriverOwnership.Prepare(engineDirectory);
            string binaries = Path.Combine(engineDirectory, Assets.EngineArchitecture);
            foreach (KeyValuePair<string, string> file in Assets.EngineFiles())
                if (!Assets.EngineFileValid(Path.Combine(engineDirectory, file.Key), file.Value)) throw new InvalidDataException(String.Format(Texts.Get("EngineFilesMissing"), Path.GetFileName(file.Key)));
            File.Delete(policyPath + ".stop"); // The previous worker's stop request would end this worker at once.
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(binaries, "goodbyedpi-live.exe"), Strategies.Arguments[Strategy] + " --blacklist " + Path.GetFileName(policyPath)); // Relative: the engine cannot open a path with characters outside the system code page.
            start.WorkingDirectory = binaries; start.UseShellExecute = false; start.CreateNoWindow = true; start.WindowStyle = ProcessWindowStyle.Hidden;
            start.RedirectStandardOutput = true; start.RedirectStandardError = true;
            Process worker = new Process { StartInfo = start };
            worker.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args) { EngineLine(args.Data); };
            worker.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args) { if (args.Data != null) Log("[ERROR] " + args.Data); };
            failure = null;
            try
            {
                if (!worker.Start()) throw new InvalidOperationException("The shared engine could not be started.");
                process = worker; startedWorker = true; worker.BeginOutputReadLine(); worker.BeginErrorReadLine();
                Log("Shared engine started, PID " + worker.Id + ". Setting: " + Strategies.Names[Strategy] + " (" + Strategies.Arguments[Strategy] + ").");
            }
            catch (System.ComponentModel.Win32Exception exception) { worker.Dispose(); process = null; throw new InvalidOperationException(EngineMessages.Describe(exception.NativeErrorCode.ToString(CultureInfo.InvariantCulture)), exception); }
            catch { if (process != null && !process.HasExited) process.Kill(); worker.Dispose(); process = null; throw; }
        }
        public void Poll()
        {
            if (process == null) return;
            if (process.HasExited)
            {
                int exit = process.ExitCode; process.WaitForExit(); process.Dispose(); process = null;
                if (startedWorker) { DriverOwnership.Cleanup(engineDirectory); startedWorker = false; Log("Owned WinDivert driver stopped and service registration removed."); }
                bool requested = stopping; stopping = false; // A requested stop completed; a later Apply may start a new worker.
                if (!requested) throw new InvalidOperationException(failure ?? String.Format(Texts.Get("EngineExited"), exit));
                return;
            }
            if (stopping && DateTime.UtcNow > stopDeadline) { process.Kill(); Log("The owned engine exceeded its shutdown deadline and was terminated."); }
            string acknowledgement = policyPath + ".ack";
            try
            {
                if (!File.Exists(acknowledgement)) return;
                string[] fields = File.ReadAllText(acknowledgement).Trim().Split(' ');
                long revision; int pid;
                if (fields.Length == 3 && Int64.TryParse(fields[0], out revision) && Int32.TryParse(fields[1], out pid) && pid == process.Id)
                    AcknowledgedRevision = Math.Max(AcknowledgedRevision, revision);
            }
            catch (IOException) { }
        }
        public void Stop()
        {
            if (process == null || stopping) return;
            stopping = true; stopDeadline = DateTime.UtcNow.AddSeconds(10); File.WriteAllText(policyPath + ".stop", "stop");
        }
        public void Dispose()
        {
            if (process != null)
            {
                Stop(); if (!process.WaitForExit(11000)) process.Kill(); process.WaitForExit(); process.Dispose(); process = null;
            }
            if (startedWorker) { DriverOwnership.Cleanup(engineDirectory); startedWorker = false; }
            foreach (string suffix in new[] { "", ".tmp", ".ack", ".ack.tmp", ".stop" }) try { File.Delete(policyPath + suffix); } catch (IOException) { }
        }
    }

    internal sealed class ServiceSession
    {
        private readonly SharedEngineManager manager;
        private readonly string logFile;
        private readonly object logGate = new object();
        private bool diskLogFailed;
        public readonly ServiceDefinition Definition;
        public readonly LogBuffer Logs = new LogBuffer();
        public event Action<string> StateChanged;
        public string StateKey { get; private set; }
        internal volatile bool Desired;
        internal long RequestedRevision;
        internal DateTime Deadline;
        internal int ProbeGeneration;
        /// <summary>Endpoints reached by the last check (-1 before the first one), and when to check again after a check without internet.</summary>
        internal int Passed = -1;
        internal DateTime RetryAt = DateTime.MaxValue;
        /// <summary>Explains the current state when the general text for it says too little.</summary>
        internal string Detail { get; private set; }
        public bool IsRunning { get { return Desired || StateKey == "Stopping" || StateKey == "PolicyUnknown"; } }
        internal ServiceSession(SharedEngineManager owner, ServiceDefinition definition, string directory)
        {
            manager = owner; Definition = definition; StateKey = "Idle";
            if (directory != null) { Directory.CreateDirectory(directory); logFile = Path.Combine(directory, definition.Id.ToLowerInvariant() + "_log.txt"); }
        }
        internal void State(string value, string detail = null) { StateKey = value; Detail = detail; RetryAt = DateTime.MaxValue; Action<string> handler = StateChanged; if (handler != null) handler(value); }
        internal void Log(string value)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + value;
            Logs.Add(line);
            if (logFile == null) return;
            lock (logGate)
                try { File.AppendAllText(logFile, line + Environment.NewLine, new UTF8Encoding(false)); }
                catch (Exception exception) { if (!diskLogFailed) { diskLogFailed = true; Logs.Add("Log file could not be written: " + exception.Message); } }
        }
        public void Start(bool recheck) { if (recheck && Desired) manager.Recheck(this); else manager.Attach(this); }
        public void Stop() { manager.Detach(this); }
    }

    internal sealed class SharedEngineManager : IDisposable
    {
        private readonly IRuntimeBackend backend;
        private readonly Queue<Action> completions = new Queue<Action>();
        private readonly bool probeConnections;
        private readonly ServiceDns dns;
        private long revision;
        private volatile bool closing;
        private bool reopen;
        private bool switching; // The engine is restarting with another setting.
        private int searchStart = -1, searchTried, bestStrategy, bestScore;
        private bool searchExhausted; // Every setting was tried; the user's next start or check searches again.
        public readonly ServiceSession Discord;
        public readonly ServiceSession Roblox;
        public readonly ServiceSession GeneralWeb;
        public bool GeneralCoverage { get { return GeneralWeb.IsRunning; } }
        public ServiceSession[] Services { get { return new[] { Discord, Roblox, GeneralWeb }; } }
        public bool IsRunning { get { return backend.IsRunning; } }
        public int ProcessId { get { return backend.ProcessId; } }
        /// <summary>Replaced by tests; null uses real HTTPS requests.</summary>
        internal Func<ServiceSession, int, bool> Probe;
        internal Func<bool> Online = delegate { string ignored; return Reachable("https://www.microsoft.com/", out ignored) || Reachable("https://www.google.com/generate_204", out ignored); };
        public SharedEngineManager(IRuntimeBackend runtime, bool probes, ServiceDns serviceDns = null, string logDirectory = null)
        {
            backend = runtime; probeConnections = probes; dns = serviceDns;
            Discord = new ServiceSession(this, ServiceDefinition.Discord, logDirectory); Roblox = new ServiceSession(this, ServiceDefinition.Roblox, logDirectory);
            GeneralWeb = new ServiceSession(this, ServiceDefinition.GeneralWeb, logDirectory);
            backend.Output += EngineOutput;
            if (dns != null) foreach (ServiceSession service in Services)
                try { dns.Deactivate(service); } catch (Exception exception) { service.Log("Previous DNS cleanup failed: " + exception.Message); }
        }
        /// <summary>Engine lines go to the services using the shared engine, so an idle service's console stays quiet.</summary>
        private void EngineOutput(string line)
        {
            List<ServiceSession> active = new List<ServiceSession>();
            foreach (ServiceSession service in Services) if (service.IsRunning) active.Add(service);
            foreach (ServiceSession service in active.Count > 0 ? active : new List<ServiceSession>(Services)) service.Log("[ENGINE] " + line);
        }
        private void Publish()
        {
            if (switching) return; // Poll publishes the latest selection once the engine has stopped.
            SortedSet<string> domains = new SortedSet<string>(StringComparer.Ordinal);
            foreach (ServiceSession service in Services) if (service.Desired) foreach (string domain in service.Definition.Domains) domains.Add(domain);
            backend.Apply(++revision, new List<string>(domains).ToArray(), GeneralWeb.Desired);
            foreach (ServiceSession service in Services)
                if (service.StateKey == "Starting" || service.StateKey == "Stopping" || service.StateKey == "PolicyUnknown") { service.RequestedRevision = revision; service.Deadline = DateTime.UtcNow.AddSeconds(15); }
        }
        internal void Attach(ServiceSession service)
        {
            if (closing || service.IsRunning) return;
            if (service != GeneralWeb && GeneralCoverage) throw new InvalidOperationException("Stop General Web before changing individual service selections.");
            searchExhausted = false; service.Desired = true; service.State("Starting"); service.Log("Attaching " + service.Definition.Id + " rules to the shared engine.");
            try { Publish(); }
            catch (Exception exception) { service.Desired = false; service.Log(exception.Message); service.State("Failed", exception.Message); throw; }
        }
        internal void Detach(ServiceSession service)
        {
            if (closing || (!service.Desired && service.StateKey != "PolicyUnknown")) return;
            if (service != GeneralWeb && GeneralCoverage) throw new InvalidOperationException("General Web currently covers this service. Stop General Web to change its individual selection.");
            bool previous = service.Desired;
            service.Desired = false; service.ProbeGeneration++; service.State("Stopping");
            service.Log(service == GeneralWeb ? "Leaving General Web and restoring selected service coverage in the same worker." : "Removing this service's rules; the shared engine and other service stay running.");
            try { Publish(); }
            catch (Exception exception) { service.Desired = previous; service.Log(exception.Message); service.State("PolicyUnknown"); throw; }
        }
        public void Poll()
        {
            try { backend.Poll(); }
            catch (Exception exception)
            {
                EngineOutput(exception.Message); switching = false; searchStart = -1;
                foreach (ServiceSession service in Services)
                {
                    service.Desired = false; service.ProbeGeneration++;
                    try { if (dns != null) dns.Deactivate(service); service.State("Failed", exception.Message); }
                    catch (Exception cleanup) { service.Log("DNS cleanup failed: " + cleanup.Message); service.State("PolicyUnknown"); }
                }
                return;
            }
            lock (completions) while (completions.Count > 0) completions.Dequeue()();
            if (closing && reopen && !backend.IsRunning)
            {
                closing = false; reopen = false;
                foreach (ServiceSession service in Services) if (service.StateKey == "Stopping") { service.Log("The engine stopped. This service is detached."); service.State("Stopped"); }
            }
            if (closing) return;
            if (switching)
            {
                if (backend.IsRunning) return;
                switching = false;
                foreach (ServiceSession service in Services) if (service.Desired) service.State("Starting", SearchText());
                try { Publish(); }
                catch (Exception exception)
                {
                    searchStart = -1;
                    foreach (ServiceSession service in Services) if (service.Desired || service.StateKey == "Stopping") { service.Desired = false; service.Log(exception.Message); service.State("Failed", exception.Message); }
                }
                return;
            }
            foreach (ServiceSession service in Services)
            {
                if (service.Desired && service.RetryAt <= DateTime.UtcNow) CheckConnection(service);
                if (service.StateKey != "Starting" && service.StateKey != "Stopping" && service.StateKey != "PolicyUnknown") continue;
                if (backend.AcknowledgedRevision >= service.RequestedRevision)
                {
                    if (service.Desired)
                    {
                        service.Log("Engine acknowledged active rules at revision " + service.RequestedRevision + ", PID " + backend.ProcessId + ".");
                        if (probeConnections) CheckConnection(service); else service.State("Running");
                    }
                    else
                    {
                        try { if (dns != null) dns.Deactivate(service); service.Log("Engine acknowledged rule removal. This service is detached."); service.State("Stopped"); }
                        catch (Exception exception) { service.Log("DNS cleanup failed: " + exception.Message); service.Deadline = DateTime.MaxValue; service.State("PolicyUnknown"); }
                    }
                }
                else if (DateTime.UtcNow > service.Deadline)
                {
                    // An unacknowledged update leaves actual packet policy unknown. Never claim a clean detach.
                    service.Log("Rule acknowledgement timed out. Actual rule state is unknown; close the application to stop the owned engine.");
                    service.Deadline = DateTime.MaxValue; service.State("PolicyUnknown");
                }
            }
        }
        /// <summary>A check requested by the user; it may search for a working setting again.</summary>
        internal void Recheck(ServiceSession service) { searchExhausted = false; CheckConnection(service); }
        private string SearchText() { return searchStart < 0 ? null : String.Format(Texts.Get("SearchingSetting"), Math.Min(searchTried + 1, Strategies.Names.Length), Strategies.Names.Length); }

        /// <summary>
        /// Runs after every finished check. When a selected service stays unreachable although the internet works,
        /// restarts the engine with the next setting; the first one that passes every check is saved for this PC.
        /// </summary>
        private void EvaluateStrategy()
        {
            int score = 0, wanted = 0;
            foreach (ServiceSession service in new[] { Discord, Roblox })
            {
                if (!service.Desired) continue;
                if (service.Passed < 0 || service.RetryAt != DateTime.MaxValue || (service.StateKey != "Running" && service.StateKey != "Degraded")) return; // Not checked yet, offline, or a check is still running.
                score += service.Passed; wanted += service.Definition.Endpoints.Length;
            }
            if (wanted == 0) { searchStart = -1; return; }
            if (score == wanted)
            {
                if (searchStart >= 0) { searchStart = -1; backend.SaveStrategy(); EngineOutput("Working setting saved for this PC: " + Strategies.Names[backend.Strategy]); }
                return;
            }
            if (searchExhausted) return;
            if (searchStart < 0) { searchStart = bestStrategy = backend.Strategy; searchTried = 0; bestScore = -1; }
            if (score > bestScore) { bestScore = score; bestStrategy = backend.Strategy; }
            searchTried++;
            int next;
            if (searchTried < Strategies.Names.Length)
            {
                next = (searchStart + searchTried) % Strategies.Names.Length;
                EngineOutput("Checks passed: " + score + "/" + wanted + ". Trying setting " + Strategies.Names[next] + " (" + (searchTried + 1) + "/" + Strategies.Names.Length + ").");
            }
            else
            {
                next = bestStrategy; searchStart = -1; searchExhausted = true;
                EngineOutput("No setting passed every check. Keeping the best one: " + Strategies.Names[next] + " (" + bestScore + "/" + wanted + ").");
                if (next == backend.Strategy) return;
            }
            backend.Strategy = next; switching = true;
            foreach (ServiceSession service in Services) if (service.Desired) { service.ProbeGeneration++; service.State("Starting", SearchText()); }
            backend.Stop();
        }

        internal void CheckConnection(ServiceSession service)
        {
            if (!service.Desired || closing) return;
            int generation = ++service.ProbeGeneration;
            service.State("Checking", SearchText());
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (dns != null) dns.Activate(service, delegate { return !closing && service.Desired && generation == Thread.VolatileRead(ref service.ProbeGeneration); }); }
                catch (Exception exception) { service.Log("DNS update failed; existing hosts content was preserved: " + exception.Message); }
                bool dnsPassed = service != GeneralWeb || Probe != null || CheckGeneralDns(service.Log);
                bool[] reached = new bool[service.Definition.Endpoints.Length];
                System.Threading.Tasks.Parallel.For(0, reached.Length, delegate(int index)
                {
                    string endpoint = service.Definition.Endpoints[index], error = null;
                    for (int attempt = 0; attempt < 2 && !reached[index]; attempt++) // One lost request must not start a search.
                    {
                        if (closing || !service.Desired || generation != Thread.VolatileRead(ref service.ProbeGeneration)) return;
                        reached[index] = Probe == null ? Reachable(endpoint, out error) : Probe(service, index);
                    }
                    service.Log(reached[index] ? "HTTPS reachable: " + endpoint : "HTTPS probe failed: " + endpoint + " (" + error + ")");
                });
                int passed = 0;
                foreach (bool result in reached) if (result) passed++;
                bool online = passed > 0 || Online();
                lock (completions) completions.Enqueue(delegate
                {
                    if (closing || !service.Desired || generation != service.ProbeGeneration) return;
                    service.Passed = passed;
                    service.Log("HTTPS checks: " + passed + "/" + reached.Length + ".");
                    if (!online)
                    {
                        service.Log("No internet connection; the check repeats every 20 seconds.");
                        service.State("Degraded", Texts.Get("NoInternet")); service.RetryAt = DateTime.UtcNow.AddSeconds(20); return;
                    }
                    if (service == Roblox) service.Log("Web connectivity does not verify joining a game. UDP game transport must be tested in Roblox.");
                    service.State(passed == reached.Length && dnsPassed ? "Running" : "Degraded");
                    if (service != GeneralWeb) EvaluateStrategy(); // Its sites say nothing about Discord or Roblox.
                });
            });
        }
        private static bool Reachable(string endpoint, out string error)
        {
            error = null;
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(endpoint);
                request.Timeout = 5000; request.ReadWriteTimeout = 5000; request.AllowAutoRedirect = false;
                request.UserAgent = "Connection-Hub/1.0"; request.KeepAlive = false;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    int code = (int)response.StatusCode;
                    if (code < 300 || (code < 400 && SameSiteRedirect(endpoint, response.Headers["Location"]))) return true;
                    error = "HTTP " + code + " to another site"; return false;
                }
            }
            catch (WebException exception)
            {
                error = exception.Status + ": " + exception.Message;
                using (HttpWebResponse response = exception.Response as HttpWebResponse)
                    return response != null && (int)response.StatusCode >= 200 && (int)response.StatusCode < 500 && (int)response.StatusCode != 451;
            }
            catch (Exception exception) { error = exception.Message; return false; }
        }
        internal static bool SameSiteRedirect(string endpoint, string location)
        {
            if (String.IsNullOrEmpty(location)) return false;
            Uri origin = new Uri(endpoint), target;
            if (!Uri.TryCreate(origin, location, out target) || target.Scheme != Uri.UriSchemeHttps) return false;
            string[] labels = origin.Host.Split('.');
            string site = labels.Length >= 2 ? labels[labels.Length - 2] + "." + labels[labels.Length - 1] : origin.Host;
            return String.Equals(target.Host, site, StringComparison.OrdinalIgnoreCase) || target.Host.EndsWith("." + site, StringComparison.OrdinalIgnoreCase);
        }
        internal static bool CheckGeneralDns(Action<string> log)
        {
            try
            {
                byte[] query = new byte[] { 0x42, 0x51, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 7, 101, 120, 97, 109, 112, 108, 101, 3, 99, 111, 109, 0, 0, 1, 0, 1 };
                using (System.Net.Sockets.UdpClient client = new System.Net.Sockets.UdpClient(System.Net.Sockets.AddressFamily.InterNetwork))
                {
                    client.Client.ReceiveTimeout = 7000;
                    // A documentation-only destination proves that the engine answered through HTTPS.
                    client.Connect("192.0.2.53", 53); client.Send(query, query.Length);
                    IPEndPoint remote = null; byte[] answer = client.Receive(ref remote);
                    bool success = answer.Length >= 12 && answer[0] == query[0] && answer[1] == query[1] && (answer[2] & 0x80) != 0 && (answer[3] & 15) == 0 && (answer[6] != 0 || answer[7] != 0);
                    log(success ? "General DNS-over-HTTPS round-trip passed." : "General DNS-over-HTTPS returned an unsuccessful response.");
                    return success;
                }
            }
            catch (Exception exception) { log("General DNS-over-HTTPS check failed: " + exception.Message); return false; }
        }
        /// <summary>Stops every service and the engine like Stop, but services can start again once the engine has exited.</summary>
        public void StopEngine()
        {
            if (closing) return;
            Stop(); reopen = true;
        }
        public void Stop()
        {
            if (closing) { reopen = false; return; } // A final stop wins over a pending StopEngine.
            closing = true; switching = false; searchStart = -1;
            foreach (ServiceSession service in Services)
            {
                service.Desired = false; service.ProbeGeneration++; service.State("Stopping");
                try { if (dns != null) dns.Deactivate(service); } catch (Exception exception) { service.Log("DNS cleanup failed: " + exception.Message); }
            }
            backend.Stop();
        }
        public void Dispose() { try { Stop(); } finally { backend.Output -= EngineOutput; backend.Dispose(); } }
    }
}
