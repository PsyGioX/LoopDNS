// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
namespace LoopDNS;

/// Свежий каталог с public-dns.info. Чужие данные: при чтении списка адреса проверяются ещё раз.
public static class Catalog
{
    public const string Source = "https://public-dns.info/nameservers.csv";
    const int MaxBytes = 30_000_000, MaxRows = 60_000;

    public static async Task<List<string>> Download(CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = MaxBytes };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LoopDNS");
        return Parse(await http.GetStringAsync(Source, token));
    }

    /// строки в формате catalog.csv: name,country,ip,doh,tags,ip2,ip6
    public static List<string> Parse(string csv)
    {
        var rows = new List<string>();
        using var reader = new StringReader(csv);
        var header = Split(reader.ReadLine() ?? "");
        int address = header.IndexOf("ip_address"), name = header.IndexOf("name"), org = header.IndexOf("as_org"),
            country = header.IndexOf("country_code"), reliability = header.IndexOf("reliability");
        if (address < 0 || reliability < 0) return rows;
        while (rows.Count < MaxRows && reader.ReadLine() is { } line)
        {
            var p = Split(line);
            string Field(int i) => i >= 0 && i < p.Count ? p[i].Replace(',', ' ').Replace('"', ' ').Trim() : "";
            var ip = Field(address);
            if (!double.TryParse(Field(reliability), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) || r < 0.95) continue;
            if (ip.Contains('%') || !IPAddress.TryParse(ip, out var parsed)) continue;
            var title = Field(org) is { Length: > 0 } o ? o : Field(name) is { Length: > 0 } n ? n : ip;
            rows.Add(parsed.AddressFamily == AddressFamily.InterNetworkV6
                ? $"{title},{Field(country)},,,,,{ip}"
                : $"{title},{Field(country)},{ip},");
        }
        return rows;
    }

    /// поля CSV с кавычками
    static List<string> Split(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { fields.Add(field.ToString()); field.Clear(); }
            else field.Append(c);
        }
        fields.Add(field.ToString());
        return fields;
    }
}
