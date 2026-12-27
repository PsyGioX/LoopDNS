// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Кто ваш провайдер и какие DNS он выдаёт.
public static class Provider
{
    public record Network(string Ip, string Asn, string Name);
    public record Report(Network? You, IPAddress? Resolver, Network? ResolverNetwork);

    // этот домен отвечает адресом того DNS-сервера, который к нему обратился
    const string WhoAmI = "whoami.akamai.net";
    const string Api = "https://stat.ripe.net/data/";

    public static bool IsPrivate(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        // IPv6 внутри сети: loopback, fe80::/10, fec0::/10, fc00::/7
        if (b.Length == 16) return IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || (b[0] & 0xFE) == 0xFC;
        return b.Length == 4 && (b[0] is 10 or 127 || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127));
    }

    public static byte[] Query(ushort id, string domain)
    {
        var q = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in domain.Split('.'))
        {
            q.Add((byte)label.Length);
            q.AddRange(Encoding.ASCII.GetBytes(label));
        }
        q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return [.. q];
    }

    /// первый IPv4 из ответа; null, если ответ чужой, с ошибкой или обрезан
    public static IPAddress? ParseA(byte[] a, byte[] q)
    {
        if (a.Length < q.Length || a[0] != q[0] || a[1] != q[1] || (a[2] & 0x80) == 0 || (a[3] & 0x0F) != 0) return null;
        var count = a[6] << 8 | a[7];
        var i = q.Length;
        for (var n = 0; n < count; n++)
        {
            // имя: метки или ссылка из двух байт
            while (i < a.Length && a[i] != 0 && a[i] < 0xC0) i += a[i] + 1;
            if (i >= a.Length) return null;
            i += a[i] == 0 ? 1 : 2;
            if (i + 10 > a.Length) return null;
            var type = a[i] << 8 | a[i + 1];
            var length = a[i + 8] << 8 | a[i + 9];
            i += 10;
            if (i + length > a.Length) return null;
            if (type == 1 && length == 4) return new IPAddress(a.AsSpan(i, 4));
            i += length;
        }
        return null;
    }

    static async Task<IPAddress?> Ask(IPAddress server)
    {
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Connect(server, 53);
            var q = Query((ushort)RandomNumberGenerator.GetInt32(65536), WhoAmI);
            using var timeout = new CancellationTokenSource(2000);
            await udp.SendAsync(q, timeout.Token);
            return ParseA((await udp.ReceiveAsync(timeout.Token)).Buffer, q);
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException) { return null; }
    }

    static async Task<JsonElement> Get(HttpClient http, string call)
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync(Api + call));
        return doc.RootElement.GetProperty("data").Clone();
    }

    static async Task<Network?> Lookup(HttpClient http, string ip)
    {
        var asns = (await Get(http, $"network-info/data.json?sourceapp=LoopDNS&resource={Uri.EscapeDataString(ip)}")).GetProperty("asns");
        if (asns.GetArrayLength() == 0) return null;
        // номер сети приходит строкой; всё лишнее отбрасываем
        if (!uint.TryParse(asns[0].ToString(), out var asn)) return null;
        var holder = (await Get(http, $"as-overview/data.json?sourceapp=LoopDNS&resource=AS{asn}")).GetProperty("holder").GetString() ?? "";
        return new(ip, $"AS{asn}", holder.Length > 80 ? holder[..80] : holder);
    }

    /// кому принадлежит сеть с этим адресом; null, если узнать не удалось
    public static async Task<Network?> Owner(string ip)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 256 * 1024 };
        try { return await Lookup(http, ip); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// dhcp = адрес DNS, который выдала сеть (роутер или провайдер)
    public static async Task<Report> Detect(IPAddress? dhcp)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 256 * 1024 };
        Network? you = null, via = null;
        IPAddress? resolver = dhcp == null ? null : await Ask(dhcp);
        try
        {
            var ip = (await Get(http, "whats-my-ip/data.json?sourceapp=LoopDNS")).GetProperty("ip").GetString();
            if (IPAddress.TryParse(ip, out var mine)) you = await Lookup(http, mine.ToString());
            if (resolver != null) via = await Lookup(http, resolver.ToString());
        }
        // нет связи или неожиданный ответ: покажем то, что удалось узнать
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        return new(you, resolver, via);
    }

    public static string Describe(Report r, IReadOnlyList<IPAddress> dhcp)
    {
        var lines = new List<string>
        {
            r.You is { } y ? T("Provider.Info", y.Name, y.Asn) + "\n" + T("Provider.ExternalIp", y.Ip) : T("Provider.Failed"),
            "",
            dhcp.Count == 0 ? T("Provider.NoDhcp") : T("Provider.Dhcp", string.Join(", ", dhcp))
        };
        if (dhcp.Any(IsPrivate)) lines.Add(T("Provider.Private"));
        if (r.Resolver != null)
        {
            lines.Add(T("Provider.Outside", r.Resolver) + (r.ResolverNetwork is { } n ? $" — {n.Name} ({n.Asn})" : ""));
            if (r.You != null && r.ResolverNetwork != null)
                lines.Add(T(r.You.Asn == r.ResolverNetwork.Asn ? "Provider.Same" : "Provider.Other"));
        }
        else if (dhcp.Count > 0) lines.Add(T("Provider.Unknown"));
        lines.Add("");
        lines.Add(T("Provider.Vpn"));
        return string.Join("\n", lines);
    }
}
