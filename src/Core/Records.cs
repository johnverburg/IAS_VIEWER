using System;
using System.Collections.Generic;
using System.Globalization;

namespace JohnnyBravo.IasViewer.Core
{
    public enum LogFormat { Unknown, Dts, Odbc, Ias }

    /// <summary>One line of an NPS / IAS accounting log (any of the three formats).</summary>
    public sealed class IasRecord
    {
        public DateTime Time;
        public string Server = "", Service = "", User = "", FqUser = "", CalledStation = "", CallingStation = "",
                      FramedIp = "", NasId = "", NasIp = "", NasPort = "", ClientIp = "", ClientName = "", NasPortType = "",
                      Policy = "", ProxyPolicy = "", SessionId = "", Class = "", EapType = "", ClientVendor = "";
        public int PacketType = -1, Reason = -1, AuthType = -1, AcctStatus = -1, TerminateCause = -1, SessionTime = -1;
        public long InOctets = -1, OutOctets = -1;
        public LogFormat Format;
        public string File = "", Raw = "";
        public int Line;

        public bool IsRequest => PacketType == 1;
        public bool IsAccept => PacketType == 2;
        public bool IsReject => PacketType == 3;
        public bool IsAccounting => PacketType == 4 || PacketType == 5;
        public bool IsFailure => IsReject || (Reason > 0 && PacketType != 4 && PacketType != 5);

        /// <summary>Best name for the user: User-Name, else the fully qualified one.</summary>
        public string Who => User.Length > 0 ? User : FqUser;
        /// <summary>The RADIUS client (access point, switch, firewall).</summary>
        public string Client => ClientName.Length > 0 ? ClientName : ClientIp.Length > 0 ? ClientIp : NasIp;
    }

    /// <summary>A connection attempt: request → accept/reject → accounting start … stop.</summary>
    public sealed class Connect
    {
        public DateTime Start, Stop;
        public string User = "", Client = "", NasIp = "", CallingStation = "", FramedIp = "", Policy = "", SessionId = "", Server = "";
        public long InOctets = -1, OutOctets = -1;
        public int Reason = -1, TerminateCause = -1, AuthType = -1;
        public bool Responded, Accepted, HasSession, Stopped;
        public List<IasRecord> Records = new List<IasRecord>();
        public TimeSpan Duration => Stop >= Start ? Stop - Start : TimeSpan.Zero;
    }

    /// <summary>Names for the numbers in the logs.</summary>
    public static class Lookup
    {
        static readonly Dictionary<int, string> Packet = new Dictionary<int, string>
        {
            [1] = "Access-Request", [2] = "Access-Accept", [3] = "Access-Reject", [4] = "Accounting-Request",
            [5] = "Accounting-Response", [11] = "Access-Challenge", [12] = "Status-Server", [13] = "Status-Client",
            [40] = "Disconnect-Request", [41] = "Disconnect-ACK", [42] = "Disconnect-NAK", [43] = "CoA-Request", [44] = "CoA-ACK", [45] = "CoA-NAK",
        };

        public static readonly Dictionary<int, string> ReasonNames = new Dictionary<int, string>
        {
            [0] = "IAS_SUCCESS", [1] = "IAS_INTERNAL_ERROR", [2] = "IAS_ACCESS_DENIED", [3] = "IAS_MALFORMED_REQUEST",
            [4] = "IAS_GLOBAL_CATALOG_UNAVAILABLE", [5] = "IAS_DOMAIN_UNAVAILABLE", [6] = "IAS_SERVER_UNAVAILABLE",
            [7] = "IAS_NO_SUCH_DOMAIN", [8] = "IAS_NO_SUCH_USER",
            [16] = "IAS_AUTH_FAILURE", [17] = "IAS_CHANGE_PASSWORD_FAILURE", [18] = "IAS_UNSUPPORTED_AUTH_TYPE",
            [32] = "IAS_LOCAL_USERS_ONLY", [33] = "IAS_PASSWORD_MUST_CHANGE", [34] = "IAS_ACCOUNT_DISABLED",
            [35] = "IAS_ACCOUNT_EXPIRED", [36] = "IAS_ACCOUNT_LOCKED_OUT", [37] = "IAS_INVALID_LOGON_HOURS",
            [38] = "IAS_ACCOUNT_RESTRICTION", [48] = "IAS_NO_POLICY_MATCH",
            [64] = "IAS_DIALIN_LOCKED_OUT", [65] = "IAS_DIALIN_DISABLED", [66] = "IAS_INVALID_AUTH_TYPE",
            [67] = "IAS_INVALID_CALLING_STATION", [68] = "IAS_INVALID_DIALIN_HOURS", [69] = "IAS_INVALID_CALLED_STATION",
            [70] = "IAS_INVALID_PORT_TYPE", [71] = "IAS_INVALID_RESTRICTION", [80] = "IAS_NO_RECORD",
            [96] = "IAS_SESSION_TIMEOUT", [97] = "IAS_UNEXPECTED_REQUEST",
        };

        static readonly Dictionary<int, string> Auth = new Dictionary<int, string>
        {
            [1] = "PAP", [2] = "CHAP", [3] = "MS-CHAP", [4] = "MS-CHAP v2", [5] = "EAP", [6] = "ARAP", [7] = "Unauthenticated",
            [8] = "Extension", [9] = "MS-CHAP v1 CPW", [10] = "MS-CHAP v2 CPW", [11] = "PEAP",
        };

        static readonly Dictionary<int, string> Terminate = new Dictionary<int, string>
        {
            [1] = "User-Request", [2] = "Lost-Carrier", [3] = "Lost-Service", [4] = "Idle-Timeout", [5] = "Session-Timeout",
            [6] = "Admin-Reset", [7] = "Admin-Reboot", [8] = "Port-Error", [9] = "NAS-Error", [10] = "NAS-Request",
            [11] = "NAS-Reboot", [12] = "Port-Unneeded", [13] = "Port-Preempted", [14] = "Port-Suspended",
            [15] = "Service-Unavailable", [16] = "Callback", [17] = "User-Error", [18] = "Host-Request",
            [19] = "Supplicant-Restart", [20] = "Reauthentication-Failure", [21] = "Port-Reinitialized",
            [22] = "Port-Administratively-Disabled", [23] = "Lost-Power",
        };

        static readonly Dictionary<int, string> Status = new Dictionary<int, string>
        {
            [1] = "Start", [2] = "Stop", [3] = "Interim-Update", [7] = "Accounting-On", [8] = "Accounting-Off",
        };

        static readonly Dictionary<int, string> PortType = new Dictionary<int, string>
        {
            [0] = "Async", [1] = "Sync", [2] = "ISDN Sync", [3] = "ISDN Async V.120", [4] = "ISDN Async V.110", [5] = "Virtual",
            [15] = "Ethernet", [16] = "xDSL", [17] = "Cable", [18] = "Wireless - Other", [19] = "Wireless - IEEE 802.11",
        };

        static string Get(Dictionary<int, string> d, int v) { string s; return v < 0 ? "" : d.TryGetValue(v, out s) ? s : v.ToString(CultureInfo.InvariantCulture); }

        public static string PacketName(int v) => Get(Packet, v);
        public static string ReasonName(int v) { string s; return v < 0 ? "" : ReasonNames.TryGetValue(v, out s) ? s : "Reason-Code " + v; }
        public static string AuthName(int v) => Get(Auth, v);
        public static string TerminateName(int v) => Get(Terminate, v);
        public static string StatusName(int v) => Get(Status, v);
        public static string PortTypeName(string v) { int n; return int.TryParse(v, out n) && PortType.ContainsKey(n) ? PortType[n] : v; }

        /// <summary>Short human explanation of a reason code (localised).</summary>
        public static string ReasonText(int v) => v < 0 ? "" : I18n.Has("rc_" + v) ? I18n.T("rc_" + v) : ReasonName(v);
    }
}
