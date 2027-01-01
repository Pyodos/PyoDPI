using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordDpiApp
{
    internal sealed class ServiceDns
    {
        [DllImport("dnsapi.dll")] private static extern bool DnsFlushResolverCache();
        private readonly string hostsPath;
        private readonly bool flushCache;
        private readonly object gate = new object();
        public ServiceDns(string path, bool flushDns = true) { hostsPath = path; flushCache = flushDns; }
        internal static string ReplaceBlock(string source, string id, string[] entries)
        {
            if (id != "Discord" && id != "Roblox") throw new ArgumentException("Unknown service identity.");
            if (id == "Discord")
            {
                const string legacyBegin = "# BEGIN Discord Smart Bypass (managed)";
                const string legacyEnd = "# END Discord Smart Bypass (managed)";
                int start = source.IndexOf(legacyBegin, StringComparison.Ordinal), finish = source.IndexOf(legacyEnd, StringComparison.Ordinal);
                if (start >= 0 || finish >= 0)
                {
                    if (start < 0 || finish < start + legacyBegin.Length) throw new InvalidDataException("The legacy managed hosts block is malformed.");
                    string[] allowed = { "discord.com", "gateway.discord.gg", "cdn.discordapp.com", "discordapp.com", "discordapp.net", "media.discordapp.net", "discord.media", "updates.discord.com" };
                    foreach (string line in source.Substring(start + legacyBegin.Length, finish - start - legacyBegin.Length).Split('\n'))
                    {
                        string text = line.Trim(); if (text.Length == 0) continue;
                        string[] fields = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries); IPAddress address;
                        if (fields.Length != 2 || !IPAddress.TryParse(fields[0], out address) || Array.IndexOf(allowed, fields[1]) < 0)
                            throw new InvalidDataException("The legacy managed hosts block contains unrecognized entries. Existing content was preserved.");
                    }
                    source = RewriteBlock(source, legacyBegin, legacyEnd, new string[0]);
                }
            }
            string begin = "# BEGIN Connection Hub " + id;
            string end = "# END Connection Hub " + id;
            return RewriteBlock(source, begin, end, entries);
        }
        private static string RewriteBlock(string source, string begin, string end, string[] entries)
        {
            int first = source.IndexOf(begin, StringComparison.Ordinal);
            int last = source.IndexOf(end, StringComparison.Ordinal);
            if ((first >= 0) != (last >= 0) || (first >= 0 && (last < first || source.IndexOf(begin, first + begin.Length, StringComparison.Ordinal) >= 0 || source.IndexOf(end, last + end.Length, StringComparison.Ordinal) >= 0)))
                throw new InvalidDataException("The managed hosts block is malformed. Existing hosts content was preserved.");
            if (first >= 0)
            {
                // Match whole marker lines so user text containing a marker is never removed.
                if ((first > 0 && source[first - 1] != '\n') || (last > 0 && source[last - 1] != '\n'))
                    throw new InvalidDataException("A hosts ownership marker is not a complete line.");
                int after = last + end.Length;
                if (after < source.Length && source[after] == '\r') after++;
                if (after < source.Length && source[after] == '\n') after++;
                else if (after < source.Length) throw new InvalidDataException("A hosts ownership marker has unexpected trailing text.");
                int firstAfter = first + begin.Length;
                if (firstAfter < source.Length && source[firstAfter] != '\r' && source[firstAfter] != '\n')
                    throw new InvalidDataException("A hosts ownership marker has unexpected trailing text.");
                source = source.Remove(first, after - first);
            }
            if (entries.Length == 0) return source;
            string newline = source.Contains("\r\n") ? "\r\n" : "\n";
            if (source.Length > 0 && !source.EndsWith("\n", StringComparison.Ordinal)) source += newline;
            return source + begin + newline + String.Join(newline, entries) + newline + end + newline;
        }
        private void Update(string id, string[] entries)
        {
            byte[] before = File.ReadAllBytes(hostsPath);
            Encoding encoding; string source;
            try { using (StreamReader reader = new StreamReader(new MemoryStream(before), new UTF8Encoding(false, true), true)) { source = reader.ReadToEnd(); encoding = reader.CurrentEncoding; } }
            catch (DecoderFallbackException) { encoding = Encoding.Default; source = encoding.GetString(before); }
            string updated = ReplaceBlock(source, id, entries);
            if (updated == source) return;
            // Write beside the destination so replacement stays on the same volume and preserves its ACL.
            string temporary = hostsPath + ".connection-hub-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, updated, encoding);
                byte[] latest = File.ReadAllBytes(hostsPath);
                if (Convert.ToBase64String(before) != Convert.ToBase64String(latest)) throw new IOException("Hosts changed during the update. Retry without overwriting the other changes.");
                File.Replace(temporary, hostsPath, null);
                if (flushCache) DnsFlushResolverCache();
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static bool PublicAddress(string value)
        {
            IPAddress address;
            if (!IPAddress.TryParse(value, out address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] > 0 && bytes[0] < 224 && bytes[0] != 10 && bytes[0] != 127 &&
                !(bytes[0] == 169 && bytes[1] == 254) && !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) &&
                !(bytes[0] == 192 && bytes[1] == 168) && !(bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127);
        }
        public void Activate(ServiceSession service, Func<bool> stillActive)
        {
            if (service.Definition.Id == "GeneralWeb") { service.Log("Public UDP DNS is resolved over HTTPS by the shared engine. Local DNS is preserved."); return; }
            List<string> hosts = new List<string>();
            foreach (string endpoint in service.Definition.Endpoints) hosts.Add(new Uri(endpoint).Host);
            if (service.Definition.Id == "Discord") hosts.Add("gateway.discord.gg");
            else hosts.AddRange(new[] { "auth.roblox.com", "assetdelivery.roblox.com", "games.roblox.com" });
            List<string> entries = new List<string>();
            // IP endpoints first: some networks answer the resolver's own name with a wrong address.
            string[] resolvers = { "https://1.1.1.1/dns-query", "https://8.8.8.8/resolve", "https://cloudflare-dns.com/dns-query", "https://dns.google/resolve" };
            int resolver = 0;
            for (int index = 0; index < hosts.Count && resolver < resolvers.Length; )
            {
                string host = hosts[index];
                if (!stillActive()) return;
                try
                {
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(resolvers[resolver] + "?name=" + Uri.EscapeDataString(host) + "&type=A");
                    request.Accept = "application/dns-json"; request.Timeout = 4000; request.ReadWriteTimeout = 4000;
                    using (WebResponse response = request.GetResponse())
                    using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                    {
                        Dictionary<string, object> payload = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                        object answers;
                        if (payload.TryGetValue("Answer", out answers))
                            foreach (object item in (System.Collections.IEnumerable)answers)
                            {
                                Dictionary<string, object> answer = item as Dictionary<string, object>;
                                object type, data;
                                if (answer != null && answer.TryGetValue("type", out type) && Convert.ToInt32(type) == 1 && answer.TryGetValue("data", out data) && PublicAddress(Convert.ToString(data)))
                                { entries.Add(Convert.ToString(data) + " " + host); break; }
                            }
                    }
                    index++;
                }
                catch (Exception exception) { service.Log("DNS resolver " + new Uri(resolvers[resolver]).Host + " failed: " + exception.Message); resolver++; } // Ask the next resolver for the same host.
            }
            lock (gate)
            {
                if (!stillActive()) return;
                if (entries.Count == 0) { service.Log("No verified DNS answers were available. Existing hosts content was preserved."); return; }
                Update(service.Definition.Id, entries.ToArray());
                service.Log("Applied " + entries.Count + " verified DNS entries in this service's managed hosts block.");
            }
        }
        public void Deactivate(ServiceSession service)
        {
            if (service.Definition.Id == "GeneralWeb") return;
            lock (gate) { Update(service.Definition.Id, new string[0]); service.Log("Removed this service's managed DNS entries."); }
        }
    }
}
