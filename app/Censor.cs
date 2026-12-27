// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
namespace LoopDNS;

/// Проверка блокировок: ответы DNS сравниваются с эталонными DoH, затем пробуется соединение с сайтом.
public static class Censor
{
    public enum Dns { Ok, Blocked, Suspicious, NoReply, Skipped }
    public enum Link { Ok, NoConnect, Reset, BadCertificate, Unknown }
    public enum Level { Unknown, Green, Yellow, Red }

    public record Site(string Domain, bool Filter, string Category);
    public record Reply(int Code, IPAddress[] Ips);
    public record SiteResult(string Domain, bool Filter, string Category, Dns Dns, Link Link, string Ips);
    public record Report(DateTime Time, bool Doh, Level Level, bool Hijack, List<SiteResult> Sites);

    static readonly string[] References = ["https://cloudflare-dns.com/dns-query", "https://dns.google/dns-query"];

    public static List<Site> ReadSites(IEnumerable<string> lines) => lines.Select(l => l.Trim().Split(','))
        .Where(p => p.Length == 3 && !p[0].StartsWith('#') && Uri.CheckHostName(p[0]) == UriHostNameType.Dns && p[0].Length <= 100)
        .Select(p => new Site(p[0], p[1] == "filter", p[2])).Take(100).ToList();

    /// null = ответ чужой, обрезан или испорчен
    public static Reply? Parse(byte[] a, byte[] q)
    {
        if (a.Length < q.Length || a.Length < 12 || a[0] != q[0] || a[1] != q[1] || (a[2] & 0x80) == 0 || (a[2] & 0x02) != 0) return null;
        var ips = new List<IPAddress>();
        var i = q.Length;
        for (var n = a[6] << 8 | a[7]; n > 0; n--)
        {
            while (i < a.Length && a[i] != 0 && a[i] < 0xC0) i += a[i] + 1;
            if (i >= a.Length) return null;
            i += a[i] == 0 ? 1 : 2;
            if (i + 10 > a.Length) return null;
            var type = a[i] << 8 | a[i + 1];
            var length = a[i + 8] << 8 | a[i + 9];
            i += 10;
            if (i + length > a.Length) return null;
            if (type == 1 && length == 4) ips.Add(new IPAddress(a.AsSpan(i, 4)));
            i += length;
        }
        return new(a[3] & 0x0F, [.. ips]);
    }

    /// адрес-заглушка: публичный сайт не может жить на нём
    public static bool IsSinkhole(IPAddress ip) => ip.Equals(IPAddress.Any) || IPAddress.IsLoopback(ip) || Provider.IsPrivate(ip);

    public static Dns Classify(Reply? answer, Reply? reference)
    {
        // эталон не знает такого адреса: сравнивать не с чем
        if (reference is not { Code: 0, Ips.Length: > 0 }) return Dns.Skipped;
        if (answer == null) return Dns.NoReply;
        if (answer.Code is 3 or 5) return Dns.Blocked; // «не существует» или отказ
        if (answer.Code != 0 || answer.Ips.Length == 0) return Dns.Suspicious;
        return answer.Ips.All(IsSinkhole) ? Dns.Blocked : Dns.Ok;
    }

    public static Level Rate(IReadOnlyList<SiteResult> sites, bool hijack)
    {
        var tested = sites.Where(s => !s.Filter && s.Dns != Dns.Skipped).ToList();
        if (tested.Count == 0 || tested.All(s => s.Dns == Dns.NoReply)) return Level.Unknown;
        if (tested.Any(s => s.Dns == Dns.Blocked)) return Level.Red;
        return hijack || tested.Any(s => s.Dns != Dns.Ok) ? Level.Yellow : Level.Green;
    }

    static async Task<Reply?> Ask(HttpClient http, string doh, string ip, string domain, CancellationToken token)
    {
        var q = Provider.Query((ushort)RandomNumberGenerator.GetInt32(65536), domain);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(2500);
                if (doh != "")
                {
                    using var body = new ByteArrayContent(q);
                    body.Headers.ContentType = new("application/dns-message");
                    using var response = await http.PostAsync(doh, body, timeout.Token);
                    if (response.IsSuccessStatusCode) return Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token), q);
                }
                else
                {
                    var server = IPAddress.Parse(ip);
                    using var udp = new UdpClient(server.AddressFamily);
                    udp.Connect(server, 53);
                    await udp.SendAsync(q, timeout.Token);
                    return Parse((await udp.ReceiveAsync(timeout.Token)).Buffer, q);
                }
            }
            catch (Exception e) when (e is SocketException or HttpRequestException or OperationCanceledException or FormatException)
            {
                token.ThrowIfCancellationRequested();
            }
        }
        return null;
    }

    /// TCP и TLS с именем сайта: так видно блокировку по адресу или по имени
    static async Task<Link> Connect(IPAddress ip, string domain, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(4000);
        using var tcp = new TcpClient(AddressFamily.InterNetwork);
        try { await tcp.ConnectAsync(ip, 443, timeout.Token); }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return Link.NoConnect;
        }
        var badCertificate = false;
        using var tls = new SslStream(tcp.GetStream(), false, (_, _, _, errors) => !(badCertificate = errors != SslPolicyErrors.None));
        try
        {
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = domain }, timeout.Token);
            return Link.Ok;
        }
        catch (Exception e) when (e is AuthenticationException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return badCertificate ? Link.BadCertificate : Link.Reset;
        }
    }

    static async Task<SiteResult> CheckSite(HttpClient http, string doh, string ip, Site site, CancellationToken token)
    {
        var references = await Task.WhenAll(References.Select(r => Ask(http, r, "", site.Domain, token)));
        var reference = references.FirstOrDefault(r => r is { Code: 0, Ips.Length: > 0 });
        var answer = await Ask(http, doh, ip, site.Domain, token);
        var dns = Classify(answer, reference);
        var link = Link.Unknown;
        if (reference != null && !site.Filter) link = await Connect(reference.Ips[0], site.Domain, token);
        // другие адреса сами по себе норма (CDN), поэтому проверяем, отвечает ли там настоящий сайт
        if (dns == Dns.Ok && !site.Filter && link == Link.Ok && !answer!.Ips.Intersect(references.SelectMany(r => r?.Ips ?? [])).Any()
            && await Connect(answer.Ips[0], site.Domain, token) != Link.Ok)
            dns = Dns.Suspicious;
        return new(site.Domain, site.Filter, site.Category, dns, link, string.Join(", ", answer?.Ips.Take(4) ?? Enumerable.Empty<IPAddress>()));
    }

    /// doh = "" означает обычный DNS по адресу ip
    public static async Task<Report> Check(string doh, string ip, IReadOnlyList<Site> sites, Action<int> progress, CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 64 * 1024 };
        using var gate = new SemaphoreSlim(4);
        var done = 0;
        var results = await Task.WhenAll(sites.Select(async s =>
        {
            await gate.WaitAsync(token);
            try
            {
                var r = await CheckSite(http, doh, ip, s, token);
                progress(Interlocked.Increment(ref done));
                return r;
            }
            finally { gate.Release(); }
        }));
        // несуществующее имя: честный сервер не выдаст для него адрес
        var fake = $"loopdns-{RandomNumberGenerator.GetHexString(16, true)}.com";
        var hijack = await Ask(http, doh, ip, fake, token) is { Code: 0, Ips.Length: > 0 };
        return new(DateTime.Now, doh != "", Rate(results, hijack), hijack, [.. results]);
    }
}
