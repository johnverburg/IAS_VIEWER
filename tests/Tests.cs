using System;
using System.IO;
using System.Linq;
using System.Threading;
using JohnnyBravo.IasViewer.Core;

static class Tests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

    static int Main()
    {
        // 1. legacy IAS format (example from the Microsoft documentation)
        var ias = Parser.Parse("10.10.10.10,client,06/04/1999,14:42:19,NPS,CLIENTCOMP,6,2,7,1,5,9,61,5,64,1,65,1,31,1");
        Check(ias != null && ias.Format == LogFormat.Ias && ias.User == "client" && ias.Server == "CLIENTCOMP" && ias.Time == new DateTime(1999, 6, 4, 14, 42, 19), "IAS format header");
        var ias2 = Parser.Parse("10.0.0.5,EXAMPLE\\jan,12/08/2026,17:18:09,IAS,NPS01,4128,AP-1,4108,10.0.0.5,4136,2,4142,0,4149,Wifi,4127,11");
        Check(ias2 != null && ias2.PacketType == 2 && ias2.Reason == 0 && ias2.ClientName == "AP-1" && ias2.Policy == "Wifi" && ias2.AuthType == 11, "IAS format attributes");

        // 2. database-compatible (ODBC) format, unquoted date/time as NPS writes it
        var o = Parser.Parse("\"NPS01\",\"IAS\",12/08/2026,17:31:14,3,\"paul@example.nl\",\"example.nl/Users/paul\",\"00-09-0F:WIFI\",\"3C-22-FB-01-02-03\",,,\"AP-2\",\"10.10.1.22\",,0,\"10.10.1.22\",\"AP-2\",,,19,,,,11,\"Secure Wireless\",16,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,\"Use Windows auth, all users\",1,,,,");
        Check(o != null && o.Format == LogFormat.Odbc && o.IsReject && o.Reason == 16 && o.User == "paul@example.nl" && o.CallingStation == "3C-22-FB-01-02-03"
              && o.ClientName == "AP-2" && o.Policy == "Secure Wireless" && o.AuthType == 11 && o.ProxyPolicy == "Use Windows auth, all users", "ODBC format fields");

        // 3. DTS compliant XML
        var d = Parser.Parse("<Event><Timestamp data_type=\"4\">12/08/2026 17:17:55.123</Timestamp><Computer-Name data_type=\"1\">NPS01</Computer-Name><Event-Source data_type=\"1\">IAS</Event-Source><User-Name data_type=\"1\">R&amp;D\\anna</User-Name><Client-Friendly-Name data_type=\"1\">AP-1</Client-Friendly-Name><Packet-Type data_type=\"0\">2</Packet-Type><Reason-Code data_type=\"0\">0</Reason-Code><NP-Policy-Name data_type=\"1\">Wifi</NP-Policy-Name></Event>");
        Check(d != null && d.Format == LogFormat.Dts && d.User == "R&D\\anna" && d.IsAccept && d.Time.Millisecond == 123 && d.Policy == "Wifi", "DTS format");
        Check(Parser.Parse("garbage line") == null && Parser.Parse("") == null, "unknown lines ignored");

        // 4. whole pipeline on generated sample logs (DTS + ODBC files)
        var now = new DateTime(2026, 12, 8, 21, 15, 0);
        string dir = Demo.Create(now, 4);
        var res = Loader.Load(dir, "IN*.log", null, null, null, CancellationToken.None);
        Console.WriteLine("  files {0}, records {1}, connects {2}, skipped {3}", res.Files.Count, res.Records.Count, res.Connects.Count, res.Skipped);
        Check(res.Files.Count == 2 && res.Skipped == 0 && res.Errors.Count == 0, "sample files read without errors");
        int requests = res.Records.Count(r => r.IsRequest);
        Check(res.Connects.Count == requests, "one connect per access-request (" + requests + ")");
        Check(res.Connects.All(c => c.Responded), "every connect got its accept/reject");
        int rejects = res.Records.Count(r => r.IsReject);
        Check(res.Connects.Count(c => !c.Accepted) == rejects, "rejected connects match Access-Reject records");
        int starts = res.Records.Count(r => r.AcctStatus == 1), stops = res.Records.Count(r => r.AcctStatus == 2);
        Check(res.Connects.Count(c => c.HasSession) == starts, "accounting start attached to its connect (" + starts + ")");
        Check(res.Connects.Count(c => c.Stopped) == stops, "accounting stop closes the session (" + stops + ")");
        Check(res.Connects.Where(c => c.Stopped).All(c => c.Duration.TotalSeconds >= 1 && c.OutOctets > 0 && c.FramedIp.Length > 0 && c.TerminateCause > 0), "stopped sessions have duration, octets, IP and cause");
        var from = now.Date;
        var today = Loader.Load(dir, "IN*.log", from, null, null, CancellationToken.None);
        Check(today.Records.Count > 0 && today.Records.All(r => r.Time >= from), "period filter");
        Check(Loader.Load(dir, "nothing*.log", null, null, null, CancellationToken.None).Files.Count == 0, "mask without matches");

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}
