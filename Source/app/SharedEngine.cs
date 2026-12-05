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

    internal interface IRuntimeBackend : IDisposable
    {
        event Action<string> Output;
        bool IsRunning { get; }
        int ProcessId { get; }
        long AcknowledgedRevision { get; }
        void Apply(long revision, string[] domains, bool general);
        void Poll();
        void Stop();
    }

    internal sealed class NativeRuntimeBackend : IRuntimeBackend
    {
        private readonly string engineDirectory;
        private readonly string dataDirectory;
        private readonly string policyPath;
        private Process process;
        private bool stopping;
        private bool startedWorker;
        private DateTime stopDeadline;
        public event Action<string> Output;
        public bool IsRunning { get { return process != null; } }
        public int ProcessId { get { return process == null ? 0 : process.Id; } }
        public long AcknowledgedRevision { get; private set; }
        public NativeRuntimeBackend(string directory, string data)
        {
            engineDirectory = directory; dataDirectory = data;
            DriverOwnership.AssertCompatible(directory);
            Directory.CreateDirectory(data);
            policyPath = Path.Combine(data, "session-" + Guid.NewGuid().ToString("N") + ".live.txt");
        }
        private void Log(string line) { Action<string> handler = Output; if (!String.IsNullOrEmpty(line) && handler != null) handler(line); }
        internal static string ChooseArguments(string saved, string binding)
        {
            const string fallback = "-5 --set-ttl 5";
            try
            {
                Dictionary<string, object> record = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(saved);
                object schema, machine, name, arguments;
                if (!record.TryGetValue("schema_version", out schema) || Convert.ToInt32(schema) != 3 || !record.TryGetValue("machine_binding", out machine) || Convert.ToString(machine) != binding ||
                    !record.TryGetValue("best_strategy", out name) || !record.TryGetValue("best_args", out arguments)) return fallback;
                Dictionary<string, string> allowed = new Dictionary<string, string> {
                    { "Preset5_TTL5", "-5 --set-ttl 5" }, { "Preset5_TTL3", "-5 --set-ttl 3" }, { "Preset5_NoTTL", "-5" },
                    { "TTL3_Only", "--set-ttl 3" }, { "TTL5_Only", "--set-ttl 5" }, { "P5_FragSNI_TTL5", "-5 --frag-by-sni --set-ttl 5" }
                };
                string expected;
                return allowed.TryGetValue(Convert.ToString(name), out expected) && expected == Convert.ToString(arguments) ? expected : fallback;
            }
            catch (Exception) { return fallback; }
        }
        private string StrategyArguments()
        {
            string identity;
            try { identity = Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null)); }
            catch (Exception) { identity = Environment.MachineName; }
            if (String.IsNullOrEmpty(identity)) identity = Environment.MachineName;
            string binding;
            using (SHA256 hash = SHA256.Create()) binding = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes("DiscordSmartBypass|" + identity))).Replace("-", "").ToLowerInvariant();
            string file = Path.Combine(dataDirectory, "discord_strategy.json");
            string arguments = "-5 --set-ttl 5";
            try { if (File.Exists(file)) arguments = ChooseArguments(File.ReadAllText(file), binding); }
            catch (IOException exception) { Log("Saved strategy could not be read: " + exception.Message); }
            Log("Shared strategy: " + arguments + ". General Web controls its own HTTPS DNS and QUIC fallback; selected mode stays domain-scoped.");
            return arguments;
        }
        private static void Verify(string path, string expected)
        {
            using (SHA256 hash = SHA256.Create())
                if (BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "") != expected)
                    throw new InvalidDataException("Engine integrity check failed: " + Path.GetFileName(path));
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
                throw new PlatformNotSupportedException("Windows on ARM is not supported by the bundled driver.");
            // One packet worker owns all service rules; do not run beside a legacy instance.
            foreach (Process other in Process.GetProcessesByName("goodbyedpi")) { other.Dispose(); throw new InvalidOperationException("Close the existing GoodbyeDPI session before starting the shared engine."); }
            foreach (Process other in Process.GetProcessesByName("goodbyedpi-live")) { other.Dispose(); throw new InvalidOperationException("Another shared engine is already running. Close it before retrying."); }
            string architecture = Environment.Is64BitOperatingSystem ? "x86_64" : "x86";
            string binaries = Path.Combine(engineDirectory, architecture);
            Dictionary<string, string> hashes = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, string>>(Assets.ReadPayloadText("shared_engine_hashes.json"));
            Verify(Path.Combine(binaries, "goodbyedpi-live.exe"), hashes[architecture]);
            Verify(Path.Combine(binaries, "WinDivert.dll"), architecture == "x86_64" ? "6110BFA44667405179C3E15E12AF1B62037E447ED59B054B19042032995E6C7E" : "625FFDD95BFABFF32D0E8A95BEABCD303C01C8BBA73B90402D4E84D6E15DD8E5");
            Verify(Path.Combine(binaries, Environment.Is64BitOperatingSystem ? "WinDivert64.sys" : "WinDivert32.sys"), Environment.Is64BitOperatingSystem ? "E69B5BA3F0CD6CFB2983E442636E7F0B342B61B15264B0328317D4559C82CF50" : "29CA5CEB59C9C6993A349E82B1FD46078E6F8A302764153AB84FA22E382FCDCA");
            File.Delete(policyPath + ".stop"); // The previous worker's stop request would end this worker at once.
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(binaries, "goodbyedpi-live.exe"), StrategyArguments() + " --blacklist " + Engine.Quote(policyPath));
            start.WorkingDirectory = binaries; start.UseShellExecute = false; start.CreateNoWindow = true; start.WindowStyle = ProcessWindowStyle.Hidden;
            start.RedirectStandardOutput = true; start.RedirectStandardError = true;
            Process worker = new Process { StartInfo = start };
            worker.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args) { Log(args.Data); };
            worker.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args) { if (args.Data != null) Log("[ERROR] " + args.Data); };
            try
            {
                if (!worker.Start()) throw new InvalidOperationException("The shared engine could not be started.");
                process = worker; startedWorker = true; worker.BeginOutputReadLine(); worker.BeginErrorReadLine();
                Log("Shared engine started, PID " + worker.Id + ". Runtime service changes preserve this process.");
            }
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
                if (!requested) throw new InvalidOperationException("The shared engine exited unexpectedly (code " + exit + ").");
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

    internal sealed class ServiceSession : IEngine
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
        public bool IsRunning { get { return Desired || StateKey == "Stopping" || StateKey == "PolicyUnknown"; } }
        internal ServiceSession(SharedEngineManager owner, ServiceDefinition definition, string directory)
        {
            manager = owner; Definition = definition; StateKey = "Idle";
            if (directory != null) { Directory.CreateDirectory(directory); logFile = Path.Combine(directory, definition.Id.ToLowerInvariant() + "_log.txt"); }
        }
        internal void State(string value) { StateKey = value; Action<string> handler = StateChanged; if (handler != null) handler(value); }
        internal void Log(string value)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + value;
            Logs.Add(line);
            if (logFile == null) return;
            lock (logGate)
                try { File.AppendAllText(logFile, line + Environment.NewLine, new UTF8Encoding(false)); }
                catch (Exception exception) { if (!diskLogFailed) { diskLogFailed = true; Logs.Add("Log file could not be written: " + exception.Message); } }
        }
        public void Start(bool recheck) { if (recheck && Desired) manager.CheckConnection(this); else manager.Attach(this); }
        public void Stop() { manager.Detach(this); }
        public void Poll() { manager.Poll(); }
        public void Dispose() { }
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
        public readonly ServiceSession Discord;
        public readonly ServiceSession Roblox;
        public readonly ServiceSession GeneralWeb;
        public bool GeneralCoverage { get { return GeneralWeb.IsRunning; } }
        public ServiceSession[] Services { get { return new[] { Discord, Roblox, GeneralWeb }; } }
        public bool IsRunning { get { return backend.IsRunning; } }
        public int ProcessId { get { return backend.ProcessId; } }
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
            service.Desired = true; service.State("Starting"); service.Log("Attaching " + service.Definition.Id + " rules to the shared engine.");
            try { Publish(); }
            catch (Exception exception) { service.Desired = false; service.Log(exception.Message); service.State("Failed"); throw; }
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
                EngineOutput(exception.Message);
                foreach (ServiceSession service in Services)
                {
                    service.Desired = false; service.ProbeGeneration++;
                    try { if (dns != null) dns.Deactivate(service); service.State("Failed"); }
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
            foreach (ServiceSession service in Services)
            {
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
        internal void CheckConnection(ServiceSession service)
        {
            if (!service.Desired || closing) return;
            int generation = ++service.ProbeGeneration;
            service.State("Checking");
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { if (dns != null) dns.Activate(service, delegate { return !closing && service.Desired && generation == Thread.VolatileRead(ref service.ProbeGeneration); }); }
                catch (Exception exception) { service.Log("DNS update failed; existing hosts content was preserved: " + exception.Message); }
                int successes = 0;
                bool dnsPassed = service != GeneralWeb || CheckGeneralDns(service.Log);
                foreach (string endpoint in service.Definition.Endpoints)
                {
                    if (closing || !service.Desired || generation != Thread.VolatileRead(ref service.ProbeGeneration)) return;
                    bool success = false;
                    try
                    {
                        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(endpoint);
                        request.Timeout = 5000; request.ReadWriteTimeout = 5000; request.AllowAutoRedirect = false;
                        request.UserAgent = "Connection-Hub/1.0"; request.KeepAlive = false;
                        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                        {
                            int code = (int)response.StatusCode;
                            success = code < 300 || (code < 400 && SameSiteRedirect(endpoint, response.Headers["Location"]));
                        }
                    }
                    catch (WebException exception)
                    {
                        using (HttpWebResponse response = exception.Response as HttpWebResponse)
                            success = response != null && (int)response.StatusCode >= 200 && (int)response.StatusCode < 500 && (int)response.StatusCode != 451;
                    }
                    catch (Exception exception) { service.Log("Probe error: " + exception.Message); }
                    if (success) successes++;
                    service.Log((success ? "HTTPS reachable: " : "HTTPS probe failed: ") + endpoint);
                }
                int passed = successes;
                lock (completions) completions.Enqueue(delegate
                {
                    if (closing || !service.Desired || generation != service.ProbeGeneration) return;
                    service.Log("HTTPS checks: " + passed + "/" + service.Definition.Endpoints.Length + ".");
                    if (service == Roblox) service.Log("Web connectivity does not verify joining a game. UDP game transport must be tested in Roblox.");
                    service.State(passed == service.Definition.Endpoints.Length && dnsPassed ? "Running" : "Degraded");
                });
            });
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
            closing = true;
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
