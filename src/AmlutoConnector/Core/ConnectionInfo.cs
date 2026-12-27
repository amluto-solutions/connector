using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace AmlutoConnector.Core;

public sealed record InfoRow(string Label, string Value);

/// <summary>What the app can tell about a connection. It reads OpenVPN and Windows only, and asks no outside service.</summary>
public static partial class ConnectionInfo
{
    [GeneratedRegex(@"PUSH: Received control message: 'PUSH_REPLY,([^\r\n]*)'")] private static partial Regex Push();
    [GeneratedRegex(@"Data Channel: cipher '([^']+)'")] private static partial Regex Data();
    [GeneratedRegex(@"Control Channel: (TLSv[\d.]+)")] private static partial Regex Control();
    [GeneratedRegex(@"\b(UDP|TCP)\w* link remote")] private static partial Regex Protocol();

    public static List<InfoRow> Read(VpnConnection c, Profile p)
    {
        string log = "";
        try { using var f = new FileStream(VpnConnection.LogFile(p), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); log = new StreamReader(f).ReadToEnd(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Make(c.TunnelAddress, c.TunnelAddress6, c.RemoteAddress, c.RemotePort, c.LocalAddress ?? OwnAddress(c.RemoteAddress), c.Server ?? p.Text.Server, c.ConnectedSince, log,
            WindowsDns(c.TunnelAddress), c.TunnelAddress is { } t ? OwnAddress("1.1.1.1") == t : null);
    }

    public static List<InfoRow> Make(string? tunnel, string? tunnel6, string? remote, string? port, string? own, string? server, DateTime? since, string log, IEnumerable<string> windowsDns, bool? allTraffic)
    {
        var rows = new List<InfoRow>();
        void Add(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) rows.Add(new(L.T(label), value)); }
        string[] push = Last(Push(), log)?.Split(',') ?? [];
        string[] Pushed(string start) => push.Where(x => x.StartsWith(start, StringComparison.Ordinal)).Select(x => x[start.Length..].Trim()).ToArray();
        var dns = Pushed("dhcp-option DNS ").Concat(Pushed("dhcp-option DNS6 ")).Concat(windowsDns).Distinct();

        Add("VPN address", tunnel); Add("VPN address (IPv6)", tunnel6);
        Add("VPN gateway", Pushed("route-gateway ").FirstOrDefault());
        Add("DNS", string.Join("\n", dns));
        Add("All internet traffic", allTraffic switch { true => L.T("Goes through the VPN"), false => L.T("Does not go through the VPN"), _ => null });
        Add("Server", server == remote ? null : server); Add("Server address", remote is null ? null : port is null ? remote : L.T("{0}, port {1}", remote, port));
        Add("Own network address", own);
        Add("Protocol", Last(Protocol(), log)); Add("Encryption", string.Join(", ", new[] { Last(Data(), log), Last(Control(), log)?.Replace("TLSv", "TLS ") }.Where(x => x is not null)));
        Add("Connected since", since?.ToLocalTime().ToString("d MMM, HH:mm:ss"));
        return rows;
        static string? Last(Regex r, string text) => r.Matches(text) is { Count: > 0 } m ? m[^1].Groups[1].Value : null;
    }

    /// <summary>The address that Windows uses to reach a target. This only asks the route table: UDP "connect" sends nothing.</summary>
    static string? OwnAddress(string? target)
    {
        if (!IPAddress.TryParse(target, out var to)) return null;
        try { using var s = new Socket(to.AddressFamily, SocketType.Dgram, ProtocolType.Udp); s.Connect(to, 53); return (s.LocalEndPoint as IPEndPoint)?.Address.ToString(); }
        catch (SocketException) { return null; }
    }

    static List<string> WindowsDns(string? tunnel)
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Select(n => n.GetIPProperties()).Where(i => i.UnicastAddresses.Any(a => a.Address.ToString() == tunnel))
                .SelectMany(i => i.DnsAddresses).Where(a => !a.IsIPv6SiteLocal).Select(a => a.ToString()).ToList();
        }
        catch (NetworkInformationException) { return []; }
    }
}
