// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
namespace LoopDNS;

/// Поддержка современных стандартов DNS. null = проверить не удалось.
public static class Standards
{
    public record Report(bool? Dnssec, bool? Edns, bool? Ipv6, bool? Https, bool? Tcp, bool? Dot);

    public const int A = 1, Aaaa = 28, Https = 65, Opt = 41;
    public record Reply(int Code, HashSet<int> Answers, bool HasOpt);

    /// запрос с EDNS0 (RFC 6891), размер ответа 1232 байта
    public static byte[] Query(ushort id, string domain, int type)
    {
        var q = Provider.Query(id, domain).ToList();
        q[^4] = (byte)(type >> 8);
        q[^3] = (byte)type;
        q[11] = 1;
        q.AddRange(new byte[] { 0, 0, Opt, 0x04, 0xD0, 0, 0, 0, 0, 0, 0 });
        return [.. q];
    }

    public static Reply? Parse(byte[] a, byte[] q)
    {
        if (a.Length < 12 || a[0] != q[0] || a[1] != q[1] || (a[2] & 0x80) == 0) return null;
        var i = 12;
        bool Name()
        {
            while (i < a.Length && a[i] != 0 && a[i] < 0xC0) i += a[i] + 1;
            if (i >= a.Length) return false;
            i += a[i] == 0 ? 1 : 2;
            return i <= a.Length;
        }
        for (var n = a[4] << 8 | a[5]; n > 0; n--)
        {
            if (!Name()) return null;
            i += 4;
        }
        var answers = new HashSet<int>();
        var opt = false;
        var count = a[6] << 8 | a[7];
        var total = count + (a[8] << 8 | a[9]) + (a[10] << 8 | a[11]);
        for (var n = 0; n < total; n++)
        {
            if (!Name() || i + 10 > a.Length) return null;
            var type = a[i] << 8 | a[i + 1];
            i += 10 + (a[i + 8] << 8 | a[i + 9]);
            if (i > a.Length) return null;
            if (n < count) answers.Add(type);
            else if (type == Opt) opt = true;
        }
        return new(a[3] & 0x0F, answers, opt);
    }

    /// проверяющий DNSSEC сервер не отдаёт домен с заведомо неверной подписью
    public static bool? Validates(Reply? good, Reply? broken) =>
        good is not { Code: 0 } || broken == null ? null : broken.Code == 2;

    static async Task<Reply?> Ask(HttpClient http, string doh, string ip, string domain, int type, bool tcp, CancellationToken token)
    {
        var q = Query((ushort)RandomNumberGenerator.GetInt32(65536), domain, type);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(2500);
            if (tcp)
            {
                var server = IPAddress.Parse(ip);
                using var client = new TcpClient(server.AddressFamily);
                await client.ConnectAsync(server, 53, timeout.Token);
                var stream = client.GetStream();
                await stream.WriteAsync((byte[])[(byte)(q.Length >> 8), (byte)q.Length, .. q], timeout.Token);
                var size = new byte[2];
                await stream.ReadExactlyAsync(size, timeout.Token);
                var answer = new byte[size[0] << 8 | size[1]];
                await stream.ReadExactlyAsync(answer, timeout.Token);
                return Parse(answer, q);
            }
            if (doh != "")
            {
                using var body = new ByteArrayContent(q);
                body.Headers.ContentType = new("application/dns-message");
                using var response = await http.PostAsync(doh, body, timeout.Token);
                return response.IsSuccessStatusCode ? Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token), q) : null;
            }
            var target = IPAddress.Parse(ip);
            using var udp = new UdpClient(target.AddressFamily);
            udp.Connect(target, 53);
            await udp.SendAsync(q, timeout.Token);
            return Parse((await udp.ReceiveAsync(timeout.Token)).Buffer, q);
        }
        catch (Exception e) when (e is SocketException or IOException or HttpRequestException or OperationCanceledException or FormatException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    static async Task<bool?> PortOpen(string ip, int port, CancellationToken token)
    {
        if (ip == "") return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(2000);
        using var client = new TcpClient(ip.Contains(':') ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync(IPAddress.Parse(ip), port, timeout.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or FormatException)
        {
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// doh = "" означает обычный DNS по адресу ip
    public static async Task<Report> Check(string doh, string ip, CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 64 * 1024 };
        var good = Ask(http, doh, ip, "example.com", A, false, token);
        var broken = Ask(http, doh, ip, "dnssec-failed.org", A, false, token);
        var v6 = Ask(http, doh, ip, "google.com", Aaaa, false, token);
        var https = Ask(http, doh, ip, "cloudflare.com", Https, false, token);
        var tcp = ip == "" ? Task.FromResult<Reply?>(null) : Ask(http, "", ip, "example.com", A, true, token);
        var dot = PortOpen(ip, 853, token);
        await Task.WhenAll(good, broken, v6, https, tcp, dot);
        static bool? Has(Reply? r, int type) => r == null ? null : r.Code == 0 && r.Answers.Contains(type);
        return new(Validates(good.Result, broken.Result), good.Result?.HasOpt, Has(v6.Result, Aaaa), Has(https.Result, Https),
            ip == "" ? null : tcp.Result is { Code: 0 }, dot.Result);
    }
}
