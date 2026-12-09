using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace JohnnyBravo.IasViewer.Core
{
    public sealed class LoadResult
    {
        public List<IasRecord> Records = new List<IasRecord>();
        public List<Connect> Connects = new List<Connect>();
        public List<string> Files = new List<string>();
        public List<string> Errors = new List<string>();
        public int Skipped;
        public long Bytes;
        public DateTime? First, Last;
    }

    public static class Loader
    {
        public const string DefaultFolder = @"C:\Windows\System32\LogFiles";
        public const string DefaultMask = "IN*.log";

        /// <summary>
        /// The log folder NPS is configured to use (from %windir%\System32\ias\ias.xml), or the default.
        /// </summary>
        public static string ConfiguredFolder()
        {
            try
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                foreach (var sys in new[] { "Sysnative", "System32" })
                {
                    string xml = Path.Combine(win, sys, "ias", "ias.xml");
                    if (!File.Exists(xml)) continue;
                    var m = Regex.Match(File.ReadAllText(xml), "<Log_File_Directory[^>]*>([^<]+)</Log_File_Directory>", RegexOptions.IgnoreCase);
                    if (m.Success) return Environment.ExpandEnvironmentVariables(m.Groups[1].Value.Trim());
                }
            }
            catch { }
            return DefaultFolder;
        }

        /// <summary>A 32-bit process on 64-bit Windows sees SysWOW64 instead of System32; use Sysnative then.</summary>
        public static string Native(string folder)
        {
            if (string.IsNullOrEmpty(folder) || Environment.Is64BitProcess || !Environment.Is64BitOperatingSystem) return folder;
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sys32 = Path.Combine(win, "System32");
            if (folder.StartsWith(sys32, StringComparison.OrdinalIgnoreCase))
                return Path.Combine(win, "Sysnative") + folder.Substring(sys32.Length);
            return folder;
        }

        public static List<FileInfo> FindFiles(string folder, string mask, DateTime? from)
        {
            var dir = new DirectoryInfo(Native(folder));
            var files = new List<FileInfo>();
            foreach (var m in (string.IsNullOrWhiteSpace(mask) ? "*.log" : mask).Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                files.AddRange(dir.GetFiles(m.Trim(), SearchOption.TopDirectoryOnly));
            return files.GroupBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                        .Where(f => from == null || f.LastWriteTime >= from.Value)
                        .OrderBy(f => f.LastWriteTime).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Reads every matching file (shared, so NPS can keep writing) and builds records and connects.</summary>
        public static LoadResult Load(string folder, string mask, DateTime? from, DateTime? to, Action<double, string> progress, CancellationToken ct)
        {
            var res = new LoadResult();
            var files = FindFiles(folder, mask, from);
            long total = Math.Max(1, files.Sum(f => f.Length)), done = 0;
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                res.Files.Add(f.FullName);
                progress?.Invoke(done / (double)total, f.Name);
                try
                {
                    using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                    using (var sr = new StreamReader(fs, Encoding.Default, true))
                    {
                        string line; int n = 0; long lastReport = 0;
                        while ((line = sr.ReadLine()) != null)
                        {
                            n++;
                            var r = Parser.Parse(line);
                            if (r == null) { if (line.Trim().Length > 0) res.Skipped++; continue; }
                            if (from != null && r.Time < from.Value) continue;
                            if (to != null && r.Time > to.Value) continue;
                            r.File = f.Name; r.Line = n;
                            res.Records.Add(r);
                            if ((n & 4095) == 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                long pos = fs.Position;
                                if (pos - lastReport > 1 << 20) { lastReport = pos; progress?.Invoke((done + pos) / (double)total, f.Name); }
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { res.Errors.Add(f.Name + ": " + ex.Message); }
                done += f.Length;
                res.Bytes += f.Length;
            }
            // stable sort on time (files may overlap)
            res.Records = res.Records.Select((r, i) => new { r, i }).OrderBy(x => x.r.Time).ThenBy(x => x.i).Select(x => x.r).ToList();
            if (res.Records.Count > 0) { res.First = res.Records[0].Time; res.Last = res.Records[res.Records.Count - 1].Time; }
            progress?.Invoke(1, "");
            res.Connects = Correlate.Build(res.Records);
            return res;
        }
    }

    /// <summary>
    /// Turns the stream of RADIUS packets into connection attempts:
    /// Access-Request → Access-Accept/Reject (same client and user, within 2 minutes), then
    /// Accounting Start/Interim/Stop (same NAS and Acct-Session-Id) for accepted attempts.
    /// </summary>
    public static class Correlate
    {
        static readonly TimeSpan ResponseWindow = TimeSpan.FromMinutes(2);
        static readonly TimeSpan SessionWindow = TimeSpan.FromMinutes(5);

        static string Key(IasRecord r) => (r.Server + "|" + (r.ClientIp.Length > 0 ? r.ClientIp : r.NasIp) + "|" + r.Who).ToLowerInvariant();
        static string UserKey(string server, string user) => (server + "|" + user).ToLowerInvariant();

        public static List<Connect> Build(List<IasRecord> records)
        {
            var list = new List<Connect>();
            var open = new Dictionary<string, Connect>();          // awaiting a response
            var accepted = new Dictionary<string, List<Connect>>(); // accepted, awaiting accounting start
            var sessions = new Dictionary<string, Connect>();      // NAS|session id

            foreach (var r in records)
            {
                if (r.PacketType == 1)
                {
                    Connect c;
                    string k = Key(r);
                    // EAP sends several requests for one attempt: keep one row while no answer arrived
                    if (open.TryGetValue(k, out c) && r.Time - c.Start <= ResponseWindow) { c.Records.Add(r); continue; }
                    c = New(r); c.Start = c.Stop = r.Time;
                    open[k] = c; list.Add(c);
                }
                else if (r.PacketType == 2 || r.PacketType == 3)
                {
                    Connect c; string k = Key(r);
                    if (!open.TryGetValue(k, out c) || r.Time - c.Start > ResponseWindow)
                    {
                        c = open.Values.Where(x => x.User.Equals(r.Who, StringComparison.OrdinalIgnoreCase) && r.Time - x.Start <= ResponseWindow)
                                .OrderByDescending(x => x.Start).FirstOrDefault();
                        if (c == null) { c = New(r); c.Start = r.Time; list.Add(c); }
                    }
                    open.Remove(Key(c.Records[0]));
                    c.Records.Add(r);
                    c.Responded = true; c.Accepted = r.PacketType == 2;
                    c.Reason = r.Reason >= 0 ? r.Reason : (c.Accepted ? 0 : -1);
                    c.Stop = r.Time;
                    if (r.Policy.Length > 0) c.Policy = r.Policy;
                    if (c.AuthType < 0) c.AuthType = r.AuthType;
                    if (c.FramedIp.Length == 0) c.FramedIp = r.FramedIp;
                    if (c.Accepted)
                    {
                        List<Connect> l; string uk = UserKey(r.Server, c.User);
                        if (!accepted.TryGetValue(uk, out l)) accepted[uk] = l = new List<Connect>();
                        l.Add(c);
                    }
                }
                else if (r.PacketType == 4 && r.AcctStatus >= 1 && r.AcctStatus <= 3)
                {
                    string sk = (r.Server + "|" + (r.NasIp.Length > 0 ? r.NasIp : r.ClientIp) + "|" + r.SessionId).ToLowerInvariant();
                    Connect c;
                    if (!sessions.TryGetValue(sk, out c) || (r.AcctStatus == 1 && c.Stopped))
                    {
                        c = null;
                        List<Connect> l;
                        if (accepted.TryGetValue(UserKey(r.Server, r.Who), out l))
                        {
                            c = l.Where(x => !x.HasSession && r.Time >= x.Start && r.Time - x.Stop <= SessionWindow).OrderByDescending(x => x.Start).FirstOrDefault();
                            l.RemoveAll(x => r.Time - x.Stop > SessionWindow || x == c);
                        }
                        if (c == null) { c = New(r); c.Start = r.Time; c.Responded = true; c.Accepted = true; c.Reason = 0; list.Add(c); }
                        c.HasSession = true; c.SessionId = r.SessionId;
                        sessions[sk] = c;
                    }
                    c.Records.Add(r);
                    if (r.FramedIp.Length > 0) c.FramedIp = r.FramedIp;
                    if (r.InOctets >= 0) c.InOctets = r.InOctets;
                    if (r.OutOctets >= 0) c.OutOctets = r.OutOctets;
                    if (r.Time > c.Stop) c.Stop = r.Time;
                    if (r.AcctStatus == 2)
                    {
                        c.Stopped = true;
                        c.TerminateCause = r.TerminateCause;
                        if (r.SessionTime >= 0)
                        {
                            var start = r.Time - TimeSpan.FromSeconds(r.SessionTime);
                            if (c.Records[0].PacketType == 4) c.Start = start;
                        }
                        sessions.Remove(sk);
                    }
                }
            }
            return list.OrderBy(c => c.Start).ToList();
        }

        static Connect New(IasRecord r) => new Connect
        {
            User = r.Who, Client = r.Client, NasIp = r.NasIp, CallingStation = r.CallingStation, FramedIp = r.FramedIp,
            Policy = r.Policy, Server = r.Server, AuthType = r.AuthType, Records = { r },
        };
    }
}
