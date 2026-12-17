using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Steam2Launcher;

public sealed class NetworkSummary
{
    public string LanIp { get; set; } = "";
    public string RadminIp { get; set; } = "";
    public string PublicIp { get; set; } = "";
    public bool HasRadmin => !string.IsNullOrWhiteSpace(RadminIp);

    public string BestDirectIp => !string.IsNullOrWhiteSpace(RadminIp) ? RadminIp
        : (!string.IsNullOrWhiteSpace(LanIp) ? LanIp : "127.0.0.1");
}

public sealed class UpnpResult
{
    public bool Success { get; set; }
    public bool IsCgnat { get; set; }
    public string RouterWanIp { get; set; } = "";
    public string ExternalIp { get; set; } = "";
    public int Port { get; set; }
    public string Message { get; set; } = "";
}

public sealed class LobbyEntry
{
    public string id { get; set; } = "";
    public string game { get; set; } = "";
    public string map { get; set; } = "";
    public string hostName { get; set; } = "";
    public string address { get; set; } = "";
    public string transport { get; set; } = "";
    public int maxPlayers { get; set; } = 16;
    public long updatedAt { get; set; }

    public string DisplayLine => $"{game} · {map} · [{transport}] · {address}";
}

/// <summary>
/// Zero-config multiplayer helper:
///   1) Built-in UPnP IGD UDP port forwarding (no Radmin, no manual router setup)
///   2) Playit.gg UDP tunnel agent auto-downloader & launcher (bypasses CGNAT; guests need nothing)
///   3) Radmin VPN (26.x.x.x) & LAN interface auto-detection
///   4) Online Lobbies browser client (/api/lobbies on Steam2 Hub)
/// </summary>
public static class MultiplayerNet
{
    public const string DefaultHubBase = "https://steam2-hub.tailsmr24.workers.dev";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    static MultiplayerNet()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Steam2Launcher/2.2");
    }

    public static NetworkSummary DetectLocalInterfaces()
    {
        var summary = new NetworkSummary();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                var props = nic.GetIPProperties();
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.") || ip.StartsWith("127.")) continue;

                    var isRadmin = nic.Name.Contains("Radmin", StringComparison.OrdinalIgnoreCase)
                        || nic.Description.Contains("Radmin", StringComparison.OrdinalIgnoreCase)
                        || ip.StartsWith("26.");
                    if (isRadmin && string.IsNullOrEmpty(summary.RadminIp))
                    {
                        summary.RadminIp = ip;
                    }
                    else if (string.IsNullOrEmpty(summary.LanIp))
                    {
                        summary.LanIp = ip;
                    }
                }
            }
        }
        catch { }
        return summary;
    }

    public static async Task<string> FetchPublicIpAsync(CancellationToken ct = default)
    {
        try
        {
            var ip = (await Http.GetStringAsync("https://api.ipify.org", ct)).Trim();
            if (IPAddress.TryParse(ip, out _)) return ip;
        }
        catch { }
        return "";
    }

    /// <summary>Returns true if IPv4 address is RFC1918 private or RFC6598 CGNAT (100.64.0.0/10).</summary>
    public static bool IsPrivateOrCgnat(string? ipStr)
    {
        if (string.IsNullOrWhiteSpace(ipStr) || !IPAddress.TryParse(ipStr.Trim(), out var ip)) return true;
        var b = ip.GetAddressBytes();
        if (b.Length != 4) return true;
        if (b[0] == 10) return true; // 10.0.0.0/8
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true; // 172.16.0.0/12
        if (b[0] == 192 && b[1] == 168) return true; // 192.168.0.0/16
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true; // 100.64.0.0/10 (CGNAT)
        if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) return true;
        return false;
    }

    /// <summary>
    /// Attempts to open a UDP port via UPnP IGD (SSDP M-SEARCH -> SOAP AddPortMapping).
    /// Also verifies Router WAN IP against Public IP to detect CGNAT / Double-NAT accurately.
    /// </summary>
    public static async Task<UpnpResult> TryOpenUpnpUdpPortAsync(int port = 27015, string description = "Steam2 Source Server", CancellationToken ct = default)
    {
        var net = DetectLocalInterfaces();
        if (string.IsNullOrWhiteSpace(net.LanIp))
            return new UpnpResult { Success = false, Port = port, Message = "Локальный IP не найден." };

        try
        {
            var location = await DiscoverUpnpGatewayLocationAsync(net.LanIp, ct);
            if (string.IsNullOrWhiteSpace(location))
                return new UpnpResult { Success = false, Port = port, Message = "Роутер не ответил на UPnP (возможно, UPnP отключён)." };

            var (controlUrl, serviceType) = await ResolveWanControlUrlAsync(location, ct);
            if (string.IsNullOrWhiteSpace(controlUrl) || string.IsNullOrWhiteSpace(serviceType))
                return new UpnpResult { Success = false, Port = port, Message = "Не найден сервис WANIPConnection / WANPPPConnection на роутере." };

            // Check Router WAN IP vs real Public IP BEFORE claiming port is reachable from Internet
            var wanIp = await TryGetUpnpExternalIpAsync(controlUrl, serviceType, ct);
            var pubIp = await FetchPublicIpAsync(ct);
            if (!string.IsNullOrWhiteSpace(wanIp) && (IsPrivateOrCgnat(wanIp) || (!string.IsNullOrWhiteSpace(pubIp) && wanIp != pubIp)))
            {
                return new UpnpResult
                {
                    Success = false,
                    IsCgnat = true,
                    RouterWanIp = wanIp,
                    ExternalIp = pubIp,
                    Port = port,
                    Message = $"Обнаружен CGNAT / серый IP провайдера (WAN роутера: {wanIp} ≠ внешний IP: {pubIp}). "
                            + "Прямой UPnP-проброс не будет доступен из интернета — используйте «Туннель Playit» (без Radmin, друзьям ничего ставить не нужно)."
                };
            }

            var soapAdd = BuildAddPortMappingSoap(serviceType, port, net.LanIp, description);
            using var req = new HttpRequestMessage(HttpMethod.Post, controlUrl)
            {
                Content = new StringContent(soapAdd, Encoding.UTF8, "text/xml")
            };
            req.Headers.Add("SOAPACTION", $"\"{serviceType}#AddPortMapping\"");

            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return new UpnpResult { Success = false, Port = port, Message = $"Роутер отклонил проброс порта ({(int)resp.StatusCode})." };

            var finalIp = !string.IsNullOrWhiteSpace(pubIp) ? pubIp : wanIp;
            return new UpnpResult
            {
                Success = true,
                RouterWanIp = wanIp,
                ExternalIp = finalIp,
                Port = port,
                Message = string.IsNullOrWhiteSpace(finalIp)
                    ? $"Порт {port}/UDP открыт через UPnP."
                    : $"Белый IP подтверждён! Порт {port}/UDP открыт: {finalIp}:{port}"
            };
        }
        catch (Exception ex)
        {
            return new UpnpResult { Success = false, Port = port, Message = "UPnP недоступен: " + ex.Message };
        }
    }

    public static string BuildAddPortMappingSoap(string serviceType, int port, string internalIp, string description)
    {
        return "<?xml version=\"1.0\"?>"
            + "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">"
            + "<s:Body>"
            + $"<u:AddPortMapping xmlns:u=\"{serviceType}\">"
            + "<NewRemoteHost></NewRemoteHost>"
            + $"<NewExternalPort>{port}</NewExternalPort>"
            + "<NewProtocol>UDP</NewProtocol>"
            + $"<NewInternalPort>{port}</NewInternalPort>"
            + $"<NewInternalClient>{internalIp}</NewInternalClient>"
            + "<NewEnabled>1</NewEnabled>"
            + $"<NewPortMappingDescription>{System.Security.SecurityElement.Escape(description)}</NewPortMappingDescription>"
            + "<NewLeaseDuration>7200</NewLeaseDuration>"
            + "</u:AddPortMapping>"
            + "</s:Body></s:Envelope>";
    }

    private static async Task<string?> DiscoverUpnpGatewayLocationAsync(string localLanIp, CancellationToken ct)
    {
        var searchTargets = new[]
        {
            "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
            "urn:schemas-upnp-org:service:WANIPConnection:1",
            "urn:schemas-upnp-org:service:WANPPPConnection:1"
        };

        // Bind explicitly to real LAN IP to avoid WinError 10065 on multi-NIC Windows (WSL/Radmin/VPN)
        var bindIp = IPAddress.TryParse(localLanIp, out var parsed) ? parsed : IPAddress.Any;
        using var udp = new UdpClient(new IPEndPoint(bindIp, 0));
        if (!Equals(bindIp, IPAddress.Any))
        {
            try
            {
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, bindIp.GetAddressBytes());
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
            }
            catch { }
        }
        udp.Client.ReceiveTimeout = 2500;
        var ep = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);

        foreach (var st in searchTargets)
        {
            var msg = $"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {st}\r\n\r\n";
            var bytes = Encoding.ASCII.GetBytes(msg);
            await udp.SendAsync(bytes, bytes.Length, ep);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(2500);
        try
        {
            while (!timeoutCts.IsCancellationRequested)
            {
                var recv = await udp.ReceiveAsync(timeoutCts.Token);
                var resp = Encoding.UTF8.GetString(recv.Buffer);
                var m = Regex.Match(resp, @"(?im)^LOCATION:\s*(\S+)");
                if (m.Success) return m.Groups[1].Value.Trim();
            }
        }
        catch { }
        return null;
    }

    private static async Task<(string? controlUrl, string? serviceType)> ResolveWanControlUrlAsync(string locationUrl, CancellationToken ct)
    {
        var xml = await Http.GetStringAsync(locationUrl, ct);
        var doc = XDocument.Parse(xml);
        var services = doc.Descendants().Where(e => e.Name.LocalName == "service");
        foreach (var svc in services)
        {
            var st = svc.Elements().FirstOrDefault(e => e.Name.LocalName == "serviceType")?.Value ?? "";
            if (st.Contains("WANIPConnection", StringComparison.OrdinalIgnoreCase)
                || st.Contains("WANPPPConnection", StringComparison.OrdinalIgnoreCase))
            {
                var ctrl = svc.Elements().FirstOrDefault(e => e.Name.LocalName == "controlURL")?.Value ?? "";
                if (!string.IsNullOrWhiteSpace(ctrl))
                {
                    var abs = new Uri(new Uri(locationUrl), ctrl).ToString();
                    return (abs, st);
                }
            }
        }
        return (null, null);
    }

    private static async Task<string> TryGetUpnpExternalIpAsync(string controlUrl, string serviceType, CancellationToken ct)
    {
        try
        {
            var body = "<?xml version=\"1.0\"?>"
                + "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">"
                + $"<s:Body><u:GetExternalIPAddress xmlns:u=\"{serviceType}\"/></s:Body></s:Envelope>";
            using var req = new HttpRequestMessage(HttpMethod.Post, controlUrl)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/xml")
            };
            req.Headers.Add("SOAPACTION", $"\"{serviceType}#GetExternalIPAddress\"");
            using var resp = await Http.SendAsync(req, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            var m = Regex.Match(text, @"<NewExternalIPAddress>([^<]+)</NewExternalIPAddress>", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }
        catch { return ""; }
    }

    /// <summary>Path to cached Playit.gg standalone CLI agent.</summary>
    public static string PlayitExePath => Path.Combine(AppInfo.DataFolder, "tools", "playit.exe");

    /// <summary>Downloads the official playit-cloud/playit-agent Windows x64 binary if not already cached.</summary>
    public static async Task<string> EnsurePlayitAgentAsync(CancellationToken ct = default)
    {
        if (File.Exists(PlayitExePath) && new FileInfo(PlayitExePath).Length > 1_000_000)
            return PlayitExePath;

        Directory.CreateDirectory(Path.GetDirectoryName(PlayitExePath)!);
        var relJson = await Http.GetStringAsync("https://api.github.com/repos/playit-cloud/playit-agent/releases/latest", ct);
        using var doc = JsonDocument.Parse(relJson);
        string? downloadUrl = null;
        if (doc.RootElement.TryGetProperty("assets", out var assets))
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (name.Contains("windows", StringComparison.OrdinalIgnoreCase)
                    && name.Contains("x86_64", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = asset.GetProperty("browser_download_url").GetString();
                    break;
                }
            }
        }
        if (string.IsNullOrWhiteSpace(downloadUrl))
            throw new InvalidOperationException("Не удалось найти playit-windows-x86_64.exe в последнем релизе GitHub.");

        var tmp = PlayitExePath + ".tmp";
        using (var resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            await src.CopyToAsync(dst, ct);
        }
        if (File.Exists(PlayitExePath)) File.Delete(PlayitExePath);
        File.Move(tmp, PlayitExePath);
        return PlayitExePath;
    }

    public static async Task<List<LobbyEntry>> FetchLobbiesAsync(string hubBase = DefaultHubBase, CancellationToken ct = default)
    {
        try
        {
            var url = hubBase.TrimEnd('/') + "/api/lobbies";
            var json = await Http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("lobbies", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                return JsonSerializer.Deserialize<List<LobbyEntry>>(arr.GetRawText()) ?? new();
            }
        }
        catch { }
        return new List<LobbyEntry>();
    }

    public static async Task<bool> PublishLobbyAsync(LobbyEntry entry, string hubBase = DefaultHubBase, CancellationToken ct = default)
    {
        try
        {
            var url = hubBase.TrimEnd('/') + "/api/lobbies";
            var json = JsonSerializer.Serialize(entry);
            using var resp = await Http.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"), ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }
}
