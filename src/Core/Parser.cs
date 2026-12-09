using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JohnnyBravo.IasViewer.Core
{
    /// <summary>
    /// Reads the three NPS/IAS log formats, line by line, detecting the format per line:
    ///   DTS compliant (XML, "&lt;Event&gt;…"), database-compatible / ODBC (quoted CSV, fixed field order)
    ///   and the legacy IAS format (header + attribute-id,value pairs).
    /// </summary>
    public static class Parser
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Field order of the database-compatible (ODBC) format, as written by NPS.</summary>
        public static readonly string[] OdbcFields =
        {
            "ComputerName", "ServiceName", "Record-Date", "Record-Time", "Packet-Type", "User-Name", "Fully-Qualified-Distinguished-Name",
            "Called-Station-ID", "Calling-Station-ID", "Callback-Number", "Framed-IP-Address", "NAS-Identifier", "NAS-IP-Address",
            "NAS-Port", "Client-Vendor", "Client-IP-Address", "Client-Friendly-Name", "Event-Timestamp", "Port-Limit", "NAS-Port-Type",
            "Connect-Info", "Framed-Protocol", "Service-Type", "Authentication-Type", "Policy-Name", "Reason-Code", "Class",
            "Session-Timeout", "Idle-Timeout", "Termination-Action", "EAP-Friendly-Name", "Acct-Status-Type", "Acct-Delay-Time",
            "Acct-Input-Octets", "Acct-Output-Octets", "Acct-Session-Id", "Acct-Authentic", "Acct-Session-Time", "Acct-Input-Packets",
            "Acct-Output-Packets", "Acct-Terminate-Cause", "Acct-Multi-Ssn-ID", "Acct-Link-Count", "Acct-Interim-Interval",
            "Tunnel-Type", "Tunnel-Medium-Type", "Tunnel-Client-Endpt", "Tunnel-Server-Endpt", "Acct-Tunnel-Conn",
            "Tunnel-Pvt-Group-ID", "Tunnel-Assignment-ID", "Tunnel-Preference", "MS-Acct-Auth-Type", "MS-Acct-EAP-Type",
            "MS-RAS-Version", "MS-RAS-Vendor", "MS-CHAP-Error", "MS-CHAP-Domain", "MS-MPPE-Encryption-Types",
            "MS-MPPE-Encryption-Policy", "Proxy-Policy-Name", "Provider-Type", "Provider-Name", "Remote-Server-Address",
            "MS-RAS-Client-Name", "MS-RAS-Client-Version",
        };

        /// <summary>RADIUS and IAS attribute ids used by the legacy IAS format.</summary>
        public static readonly Dictionary<int, string> IasIds = new Dictionary<int, string>
        {
            [1] = "User-Name", [4] = "NAS-IP-Address", [5] = "NAS-Port", [6] = "Service-Type", [7] = "Framed-Protocol",
            [8] = "Framed-IP-Address", [25] = "Class", [26] = "Vendor-Specific", [27] = "Session-Timeout", [28] = "Idle-Timeout",
            [30] = "Called-Station-ID", [31] = "Calling-Station-ID", [32] = "NAS-Identifier", [40] = "Acct-Status-Type",
            [41] = "Acct-Delay-Time", [42] = "Acct-Input-Octets", [43] = "Acct-Output-Octets", [44] = "Acct-Session-Id",
            [45] = "Acct-Authentic", [46] = "Acct-Session-Time", [47] = "Acct-Input-Packets", [48] = "Acct-Output-Packets",
            [49] = "Acct-Terminate-Cause", [50] = "Acct-Multi-Ssn-ID", [61] = "NAS-Port-Type", [64] = "Tunnel-Type",
            [65] = "Tunnel-Medium-Type", [77] = "Connect-Info", [81] = "Tunnel-Pvt-Group-ID", [85] = "Acct-Interim-Interval",
            [4108] = "Client-IP-Address", [4116] = "Client-Vendor", [4127] = "Authentication-Type", [4128] = "Client-Friendly-Name",
            [4129] = "SAM-Account-Name", [4130] = "Fully-Qualified-User-Name", [4136] = "Packet-Type", [4142] = "Reason-Code",
            [4149] = "NP-Policy-Name", [4154] = "Proxy-Policy-Name", [4155] = "Provider-Type", [4156] = "Provider-Name",
        };

        static readonly Regex XmlEl = new Regex("<([A-Za-z0-9_\\-]+)(?:\\s[^>]*)?>([^<]*)</\\1>", RegexOptions.Compiled);

        /// <summary>Parses a line; returns null for empty or unrecognised lines.</summary>
        public static IasRecord Parse(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            string t = line.TrimStart();
            try
            {
                if (t.StartsWith("<Event", StringComparison.OrdinalIgnoreCase)) return FromFields(Dts(t), LogFormat.Dts, line);
                if (t.StartsWith("\"", StringComparison.Ordinal)) return FromFields(Odbc(t), LogFormat.Odbc, line);
                var ias = Ias(t);
                return ias == null ? null : FromFields(ias, LogFormat.Ias, line);
            }
            catch { return null; }
        }

        /// <summary>All fields of a line, in log order, for the detail view.</summary>
        public static List<KeyValuePair<string, string>> Fields(string line)
        {
            string t = (line ?? "").TrimStart();
            if (t.StartsWith("<Event", StringComparison.OrdinalIgnoreCase)) return Dts(t);
            if (t.StartsWith("\"", StringComparison.Ordinal)) return Odbc(t);
            return Ias(t) ?? new List<KeyValuePair<string, string>>();
        }

        // ------------------------------------------------------------------ formats

        static List<KeyValuePair<string, string>> Dts(string line)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (Match m in XmlEl.Matches(line))
                list.Add(new KeyValuePair<string, string>(m.Groups[1].Value, Unescape(m.Groups[2].Value)));
            return list;
        }

        static List<KeyValuePair<string, string>> Odbc(string line)
        {
            var vals = SplitCsv(line);
            var list = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < vals.Count; i++)
                list.Add(new KeyValuePair<string, string>(i < OdbcFields.Length ? OdbcFields[i] : "Field-" + (i + 1), vals[i]));
            return list;
        }

        static List<KeyValuePair<string, string>> Ias(string line)
        {
            var v = SplitCsv(line);
            if (v.Count < 6) return null;
            DateTime d;
            if (!DateTime.TryParseExact(v[2] + " " + v[3], new[] { "MM/dd/yyyy HH:mm:ss", "M/d/yyyy H:mm:ss" }, Inv, DateTimeStyles.None, out d)) return null;
            var list = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("NAS-IP-Address", v[0]), new KeyValuePair<string, string>("User-Name", v[1]),
                new KeyValuePair<string, string>("Record-Date", v[2]), new KeyValuePair<string, string>("Record-Time", v[3]),
                new KeyValuePair<string, string>("ServiceName", v[4]), new KeyValuePair<string, string>("ComputerName", v[5]),
            };
            for (int i = 6; i + 1 < v.Count; i += 2)
            {
                int id; string name;
                if (int.TryParse(v[i], NumberStyles.Integer, Inv, out id) && IasIds.TryGetValue(id, out name)) { }
                else name = "Attribute-" + v[i];
                list.Add(new KeyValuePair<string, string>(name, v[i + 1]));
            }
            return list;
        }

        /// <summary>Comma split that honours "quoted, values" and "" escapes.</summary>
        public static List<string> SplitCsv(string s)
        {
            var res = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q)
                {
                    if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i++; } else q = false; }
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == ',') { res.Add(sb.ToString()); sb.Clear(); }
                else if (c != '\r' && c != '\n') sb.Append(c);
            }
            res.Add(sb.ToString());
            return res;
        }

        static string Unescape(string s) =>
            s.IndexOf('&') < 0 ? s : s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");

        // ------------------------------------------------------------------ mapping

        static IasRecord FromFields(List<KeyValuePair<string, string>> f, LogFormat fmt, string raw)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in f) if (!d.ContainsKey(kv.Key) || d[kv.Key].Length == 0) d[kv.Key] = kv.Value.Trim();
            Func<string[], string> S = names => { foreach (var n in names) { string x; if (d.TryGetValue(n, out x) && x.Length > 0) return x; } return ""; };
            Func<string[], int> N = names => { int x; return int.TryParse(S(names), NumberStyles.Integer, Inv, out x) ? x : -1; };
            Func<string[], long> L = names => { long x; return long.TryParse(S(names), NumberStyles.Integer, Inv, out x) ? x : -1; };

            var r = new IasRecord { Format = fmt, Raw = raw };
            if (fmt == LogFormat.Dts)
            {
                string ts = S(new[] { "Timestamp" });
                DateTime t;
                if (!DateTime.TryParseExact(ts, new[] { "MM/dd/yyyy HH:mm:ss.fff", "MM/dd/yyyy HH:mm:ss", "M/d/yyyy H:mm:ss.fff", "M/d/yyyy H:mm:ss" }, Inv, DateTimeStyles.None, out t)
                    && !DateTime.TryParse(ts, Inv, DateTimeStyles.None, out t)) return null;
                r.Time = t;
            }
            else
            {
                DateTime t;
                if (!DateTime.TryParseExact(S(new[] { "Record-Date" }) + " " + S(new[] { "Record-Time" }), new[] { "MM/dd/yyyy HH:mm:ss", "M/d/yyyy H:mm:ss" }, Inv, DateTimeStyles.None, out t)) return null;
                r.Time = t;
            }
            r.Server = S(new[] { "Computer-Name", "ComputerName" });
            r.Service = S(new[] { "Event-Source", "ServiceName" });
            r.User = S(new[] { "User-Name", "SAM-Account-Name" });
            r.FqUser = S(new[] { "Fully-Qualifed-User-Name", "Fully-Qualified-User-Name", "Fully-Qualified-Distinguished-Name" });
            r.CalledStation = S(new[] { "Called-Station-Id", "Called-Station-ID" });
            r.CallingStation = S(new[] { "Calling-Station-Id", "Calling-Station-ID" });
            r.FramedIp = S(new[] { "Framed-IP-Address" });
            r.NasId = S(new[] { "NAS-Identifier" });
            r.NasIp = S(new[] { "NAS-IP-Address" });
            r.NasPort = S(new[] { "NAS-Port" });
            r.NasPortType = S(new[] { "NAS-Port-Type" });
            r.ClientIp = S(new[] { "Client-IP-Address" });
            r.ClientName = S(new[] { "Client-Friendly-Name" });
            r.ClientVendor = S(new[] { "Client-Vendor" });
            r.Policy = S(new[] { "NP-Policy-Name", "Policy-Name" });
            r.ProxyPolicy = S(new[] { "Proxy-Policy-Name" });
            r.SessionId = S(new[] { "Acct-Session-Id" });
            r.Class = S(new[] { "Class" });
            r.EapType = S(new[] { "EAP-Friendly-Name" });
            r.PacketType = N(new[] { "Packet-Type" });
            r.Reason = N(new[] { "Reason-Code" });
            r.AuthType = N(new[] { "Authentication-Type" });
            r.AcctStatus = N(new[] { "Acct-Status-Type" });
            r.TerminateCause = N(new[] { "Acct-Terminate-Cause" });
            r.SessionTime = N(new[] { "Acct-Session-Time" });
            r.InOctets = L(new[] { "Acct-Input-Octets" });
            r.OutOctets = L(new[] { "Acct-Output-Octets" });
            if (r.PacketType < 0 && r.AcctStatus > 0) r.PacketType = 4;
            return r;
        }
    }
}
