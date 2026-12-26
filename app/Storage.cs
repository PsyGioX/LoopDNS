// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Sockets;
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

    public record Entry(string Name, string Ip, string Ip2, string Doh);

    public static bool IsIPv4(string s) =>
        IPAddress.TryParse(s, out var a) && a.AddressFamily == AddressFamily.InterNetwork && a.ToString() == s;

    /// null = всё верно, иначе текст ошибки
    public static string? Validate(Entry e)
    {
        if (e.Name.Length is 0 or > 60 || e.Name.Contains(',') || e.Name.Any(char.IsControl)) return "Название: от 1 до 60 символов, без запятых.";
        if (e.Ip == "" && e.Doh == "") return "Укажите IP-адрес или ссылку DoH.";
        if (e.Ip != "" && !IsIPv4(e.Ip)) return "Основной адрес должен быть IPv4, например 9.9.9.9.";
        if (e.Ip2 != "" && (e.Ip == "" || !IsIPv4(e.Ip2))) return "Запасной адрес: IPv4, и только вместе с основным.";
        if (e.Doh != "" && !(e.Doh.StartsWith("https://") && !e.Doh.Contains(',') && Uri.TryCreate(e.Doh, UriKind.Absolute, out _)))
            return "Ссылка DoH должна начинаться с https://";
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
            return File.ReadLines(Custom).Select(l => l.Split(',')).Where(p => p.Length == 4)
                .Select(p => new Entry(p[0], p[1], p[2], p[3])).Where(e => Validate(e) == null).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static void WriteFavorites(IEnumerable<string> keys) => Write(Favorites, keys);
    public static void WriteCustom(IEnumerable<Entry> list) => Write(Custom, list.Select(e => $"{e.Name},{e.Ip},{e.Ip2},{e.Doh}"));

    static void Write(string path, IEnumerable<string> lines)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(path + ".tmp", lines);
        File.Move(path + ".tmp", path, true);
    }
}
