// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Избранное и свои серверы. Файлы доступны пользователю, поэтому всё проверяется при чтении.
public static class Storage
{
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoopDNS");
    static readonly string Favorites = Path.Combine(Dir, "favorites.txt");
    static readonly string Custom = Path.Combine(Dir, "custom.csv");

    static readonly string SettingsFile = Path.Combine(Dir, "settings.txt");

    /// строки вида ключ=значение; неизвестное и испорченное пропускается
    public static Dictionary<string, string> ReadSettings()
    {
        try
        {
            if (!File.Exists(SettingsFile)) return [];
            var result = new Dictionary<string, string>();
            foreach (var p in File.ReadLines(SettingsFile).Select(l => l.Split('=', 2)).Where(p => p.Length == 2))
                result[p[0]] = p[1];
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static void WriteSettings(IReadOnlyDictionary<string, string> s) => Write(SettingsFile, s.Select(p => $"{p.Key}={p.Value}"));

    static readonly string ResultsFile = Path.Combine(Dir, "results.json");

    /// каталог, обновлённый из программы
    public static readonly string CatalogFile = Path.Combine(Dir, "catalog.csv");

    public static void WriteCatalog(IEnumerable<string> rows) => Write(CatalogFile, rows);

    public record Result(string Key, bool Doh, bool Gaming, bool Quick, Probe.PingStats? Ping, Probe.DnsStats Answer, Standards.Report? Modern = null, bool V6 = false);
    public record Results(DateTime Time, List<Result> Items);

    public static void WriteResults(Results r) => Write(ResultsFile, new[] { JsonSerializer.Serialize(r) });

    /// null = файла нет или он испорчен; невозможные числа отбрасываются
    public static Results? ReadResults()
    {
        static bool Ok(params double[] v) => v.All(x => double.IsFinite(x) && x >= -1 && x < 1_000_000);
        try
        {
            if (!File.Exists(ResultsFile) || new FileInfo(ResultsFile).Length > 32_000_000) return null;
            var r = JsonSerializer.Deserialize<Results>(File.ReadAllText(ResultsFile));
            if (r?.Items == null) return null;
            return r with
            {
                Items = r.Items.Where(x => x?.Key != null && x.Answer is { } a && Ok(a.Avg, a.Jitter, a.Loss)
                    && (x.Ping is not { } p || Ok(p.Avg, p.Min, p.Max, p.Jitter, p.Loss))).ToList()
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    static readonly string CensorFile = Path.Combine(Dir, "censorship.json");

    public static void WriteCensorship(Dictionary<string, Censor.Report> reports) => Write(CensorFile, new[] { JsonSerializer.Serialize(reports) });

    public static Dictionary<string, Censor.Report> ReadCensorship()
    {
        try
        {
            if (!File.Exists(CensorFile) || new FileInfo(CensorFile).Length > 8_000_000) return [];
            var all = JsonSerializer.Deserialize<Dictionary<string, Censor.Report>>(File.ReadAllText(CensorFile)) ?? [];
            return all.Where(p => p.Value is { Sites: not null } r && Enum.IsDefined(r.Level)
                    && r.Sites.All(s => s is { Domain: not null, Category: not null, Ips: not null } && Enum.IsDefined(s.Dns) && Enum.IsDefined(s.Link)))
                .ToDictionary();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public record Entry(string Name, string Ip, string Ip2, string Doh, string Ip6 = "", string Ip62 = "");

    public static bool IsIPv4(string s) =>
        IPAddress.TryParse(s, out var a) && a.AddressFamily == AddressFamily.InterNetwork && a.ToString() == s;

    /// IPv6 без номера интерфейса (%12)
    public static bool IsIPv6(string s) =>
        !s.Contains('%') && !s.Contains('[') && IPAddress.TryParse(s, out var a) && a.AddressFamily == AddressFamily.InterNetworkV6;

    /// одна запись на каждый адрес, чтобы их можно было сравнивать строками
    public static string Canonical6(string s) => IsIPv6(s) ? IPAddress.Parse(s).ToString() : "";

    /// null = всё верно, иначе текст ошибки
    public static string? Validate(Entry e)
    {
        if (e.Name.Length is 0 or > 60 || e.Name.Contains(',') || e.Name.Any(char.IsControl)) return T("Invalid.Name");
        if (e.Ip == "" && e.Doh == "" && e.Ip6 == "") return T("Invalid.Empty");
        if (e.Ip != "" && !IsIPv4(e.Ip)) return T("Invalid.Ip");
        if (e.Ip2 != "" && (e.Ip == "" || !IsIPv4(e.Ip2))) return T("Invalid.Ip2");
        if (e.Doh != "" && !(e.Doh.StartsWith("https://") && !e.Doh.Contains(',') && Uri.TryCreate(e.Doh, UriKind.Absolute, out _)))
            return T("Invalid.Doh");
        if (e.Ip6 != "" && !IsIPv6(e.Ip6)) return T("Invalid.Ip6");
        if (e.Ip62 != "" && (e.Ip6 == "" || !IsIPv6(e.Ip62))) return T("Invalid.Ip6");
        return null;
    }

    public static HashSet<string> ReadFavorites()
    {
        try { return File.Exists(Favorites) ? [.. File.ReadLines(Favorites)] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static List<Entry> ReadCustom()
    {
        try
        {
            if (!File.Exists(Custom)) return [];
            return File.ReadLines(Custom).Select(l => l.Split(',')).Where(p => p.Length is 4 or 6)
                .Select(p => new Entry(p[0], p[1], p[2], p[3], p.ElementAtOrDefault(4) ?? "", p.ElementAtOrDefault(5) ?? "")).Where(e => Validate(e) == null).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static void WriteFavorites(IEnumerable<string> keys) => Write(Favorites, keys);
    public static void WriteCustom(IEnumerable<Entry> list) => Write(Custom, list.Select(e => $"{e.Name},{e.Ip},{e.Ip2},{e.Doh},{e.Ip6},{e.Ip62}"));

    static void Write(string path, IEnumerable<string> lines)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(path + ".tmp", lines);
        File.Move(path + ".tmp", path, true);
    }
}
