using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace JohnnyBravo.IasViewer.Core
{
    /// <summary>Writes realistic sample logs (DTS XML and ODBC) for --demo and for the tests.</summary>
    public static class Demo
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Create(DateTime now, int days = 3)
        {
            string dir = Path.Combine(Path.GetTempPath(), "JohnnyBravo-IASViewer-demo");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "IN*.log")) try { File.Delete(f); } catch { }
            var rnd = new Random(42);
            string[] users = { "anna.dekker", "bram.visser", "chantal.smit", "daan.bakker", "eva.jansen", "floris.vos", "gijs.mulder",
                               "hanna.peters", "ivo.kok", "julia.vermeer", "kees.bos", "lotte.hendriks" };
            string[] aps = { "AP-1e-Etage", "AP-2e-Etage", "AP-Kantine", "FW-VPN01" };
            string[] apIps = { "10.10.1.21", "10.10.1.22", "10.10.1.23", "10.10.0.1" };
            var dts = new StringBuilder(); var odbc = new StringBuilder();
            DateTime start = now.Date.AddDays(-(days - 1));
            int sid = 0x4A10;
            for (int d = 0; d < days; d++)
            {
                DateTime t = start.AddDays(d).AddHours(7).AddMinutes(rnd.Next(0, 30));
                DateTime end = d == days - 1 ? now : start.AddDays(d).AddHours(19);
                while (t < end)
                {
                    int ui = rnd.Next(users.Length), ai = rnd.Next(aps.Length);
                    string user = users[ui] + (rnd.Next(3) == 0 ? "@example.nl" : "");
                    string mac = string.Format(Inv, "{0:X2}-{1:X2}-{2:X2}-{3:X2}-{4:X2}-{5:X2}", 0x3C, 0x22, 0xFB, ui * 7 % 256, ui * 13 % 256, ai * 31 % 256);
                    bool vpn = ai == 3;
                    string policy = vpn ? "Remote-Users VPN" : "Secure Wireless (802.1X)";
                    int auth = vpn ? 4 : 11;
                    int roll = rnd.Next(100);
                    int reason = roll < 86 ? 0 : roll < 92 ? 16 : roll < 96 ? 48 : roll < 98 ? 65 : 8;
                    bool odbcFile = d % 2 == 1;
                    var sb = odbcFile ? odbc : dts;
                    Func<int, int, string, string> line = (pt, rc, extra) => odbcFile
                        ? Odbc(t, pt, user, mac, apIps[ai], aps[ai], auth, rc == 0 || pt == 1 ? policy : "", rc, extra)
                        : Dts(t, pt, user, mac, apIps[ai], aps[ai], auth, rc == 0 || pt == 1 ? policy : "", rc, extra);
                    sb.AppendLine(line(1, 0, ""));
                    t = t.AddMilliseconds(rnd.Next(80, 900));
                    if (reason != 0) sb.AppendLine(line(3, reason, ""));
                    else
                    {
                        sb.AppendLine(line(2, 0, ""));
                        string ip = "10.10." + (vpn ? 50 : 20) + "." + (20 + ui);
                        string id = (sid++).ToString("X8", Inv);
                        DateTime s0 = t.AddSeconds(1);
                        int secs = rnd.Next(5) == 0 ? rnd.Next(1, 40) : rnd.Next(60, 5400);
                        DateTime s1 = s0.AddSeconds(secs);
                        if (s1 > now) s1 = now.AddSeconds(-1);
                        var tt = t; t = s0;
                        sb.AppendLine(line(4, 0, "start|" + id + "|" + ip));
                        if (s1 > s0 && s1 < now.AddSeconds(-2))
                        {
                            t = s1;
                            long inO = (long)secs * rnd.Next(2000, 90000), outO = (long)secs * rnd.Next(8000, 400000);
                            int cause = vpn ? 1 : new[] { 1, 4, 5, 2 }[rnd.Next(4)];
                            sb.AppendLine(line(4, 0, "stop|" + id + "|" + ip + "|" + (int)(s1 - s0).TotalSeconds + "|" + inO + "|" + outO + "|" + cause));
                        }
                        t = tt;
                    }
                    t = t.AddSeconds(rnd.Next(20, 900));
                }
            }
            string ym = now.ToString("yyMM", Inv);
            File.WriteAllText(Path.Combine(dir, "IN" + ym + ".log"), dts.ToString());
            if (odbc.Length > 0) File.WriteAllText(Path.Combine(dir, "IN" + ym + "_odbc.log"), odbc.ToString());
            return dir;
        }

        static string X(string name, int type, string v) => v == null || v.Length == 0 ? "" : "<" + name + " data_type=\"" + type + "\">" + v + "</" + name + ">";

        static string Dts(DateTime t, int pt, string user, string mac, string apIp, string ap, int auth, string policy, int rc, string extra)
        {
            var sb = new StringBuilder("<Event>");
            sb.Append(X("Timestamp", 4, t.ToString("MM/dd/yyyy HH:mm:ss.fff", Inv)));
            sb.Append(X("Computer-Name", 1, "NPS01")).Append(X("Event-Source", 1, "IAS"));
            sb.Append(X("User-Name", 1, user)).Append(X("Called-Station-Id", 1, "00-09-0F-AA-00-01:BRAVO-WIFI"));
            sb.Append(X("Calling-Station-Id", 1, mac)).Append(X("NAS-IP-Address", 3, apIp)).Append(X("NAS-Identifier", 1, ap));
            sb.Append(X("NAS-Port-Type", 0, ap.StartsWith("FW") ? "5" : "19")).Append(X("Client-IP-Address", 3, apIp));
            sb.Append(X("Client-Vendor", 0, "0")).Append(X("Client-Friendly-Name", 1, ap));
            sb.Append(X("Proxy-Policy-Name", 1, "Use Windows authentication for all users")).Append(X("Provider-Type", 0, "1"));
            sb.Append(X("SAM-Account-Name", 1, "EXAMPLE\\" + user.Split('@')[0]));
            sb.Append(X("Fully-Qualifed-User-Name", 1, "example.nl/Users/" + user.Split('@')[0]));
            sb.Append(X("Authentication-Type", 0, auth.ToString(Inv)));
            if (pt != 4) sb.Append(X("NP-Policy-Name", 1, policy));
            sb.Append(X("Packet-Type", 0, pt.ToString(Inv))).Append(X("Reason-Code", 0, rc.ToString(Inv)));
            if (extra.Length > 0)
            {
                var p = extra.Split('|');
                sb.Append(X("Acct-Status-Type", 0, p[0] == "start" ? "1" : "2")).Append(X("Acct-Session-Id", 1, p[1])).Append(X("Framed-IP-Address", 3, p[2]));
                if (p[0] == "stop")
                    sb.Append(X("Acct-Session-Time", 0, p[3])).Append(X("Acct-Input-Octets", 0, p[4])).Append(X("Acct-Output-Octets", 0, p[5])).Append(X("Acct-Terminate-Cause", 0, p[6]));
            }
            return sb.Append("</Event>").ToString();
        }

        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

        static string Odbc(DateTime t, int pt, string user, string mac, string apIp, string ap, int auth, string policy, int rc, string extra)
        {
            var f = new string[Parser.OdbcFields.Length];
            for (int i = 0; i < f.Length; i++) f[i] = "";
            Action<string, string> set = (n, v) => f[Array.IndexOf(Parser.OdbcFields, n)] = v;
            set("ComputerName", Q("NPS01")); set("ServiceName", Q("IAS"));
            set("Record-Date", t.ToString("MM/dd/yyyy", Inv)); set("Record-Time", t.ToString("HH:mm:ss", Inv));
            set("Packet-Type", pt.ToString(Inv)); set("User-Name", Q(user));
            set("Fully-Qualified-Distinguished-Name", Q("example.nl/Users/" + user.Split('@')[0]));
            set("Called-Station-ID", Q("00-09-0F-AA-00-01:BRAVO-WIFI")); set("Calling-Station-ID", Q(mac));
            set("NAS-Identifier", Q(ap)); set("NAS-IP-Address", Q(apIp)); set("Client-Vendor", "0");
            set("Client-IP-Address", Q(apIp)); set("Client-Friendly-Name", Q(ap)); set("NAS-Port-Type", ap.StartsWith("FW") ? "5" : "19");
            set("Authentication-Type", auth.ToString(Inv)); set("Policy-Name", Q(policy)); set("Reason-Code", rc.ToString(Inv));
            set("Proxy-Policy-Name", Q("Use Windows authentication for all users")); set("Provider-Type", "1");
            if (extra.Length > 0)
            {
                var p = extra.Split('|');
                set("Acct-Status-Type", p[0] == "start" ? "1" : "2"); set("Acct-Session-Id", Q(p[1])); set("Framed-IP-Address", Q(p[2]));
                if (p[0] == "stop") { set("Acct-Session-Time", p[3]); set("Acct-Input-Octets", p[4]); set("Acct-Output-Octets", p[5]); set("Acct-Terminate-Cause", p[6]); }
            }
            return string.Join(",", f);
        }
    }
}
