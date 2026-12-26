// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace LoopDNS;

/// Переводы. Словари lang/*.json встроены в сборку; как добавить язык, см. docs/DEVELOPERS.md.
public static class Loc
{
    const string Prefix = "lang.", Suffix = ".json";
    /// этот язык берётся, если язык Windows не поддерживается или строки нет в переводе
    public const string Fallback = "en-US";

    // язык Windows запоминается до того, как программа сменит язык интерфейса
    static readonly string SystemCode = CultureInfo.CurrentUICulture.Name;
    static readonly Dictionary<string, Dictionary<string, string>> All = Load();
    static Dictionary<string, string> current = All[Fallback];

    public static string Code { get; private set; } = Fallback;

    /// коды и самоназвания всех встроенных языков
    public static IEnumerable<(string Code, string Name)> Languages =>
        All.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => (l.Key, l.Value["_name"]));

    static Dictionary<string, Dictionary<string, string>> Load()
    {
        var assembly = typeof(Loc).Assembly;
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(Prefix) || !name.EndsWith(Suffix)) continue;
            using var stream = assembly.GetManifestResourceStream(name)!;
            result[name[Prefix.Length..^Suffix.Length]] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        }
        return result;
    }

    /// пустая строка или неизвестный код = язык Windows
    public static void Use(string preferred)
    {
        Code = Pick(preferred, SystemCode, All.Keys);
        current = All[Code];
        var culture = CultureInfo.GetCultureInfo(Code);
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    /// выбор пользователя, затем точный язык Windows, затем тот же язык другой страны
    public static string Pick(string preferred, string system, IEnumerable<string> available)
    {
        var codes = available.Order(StringComparer.Ordinal).ToList();
        string? Exact(string c) => codes.FirstOrDefault(x => x.Equals(c, StringComparison.OrdinalIgnoreCase));
        var language = system.Split('-')[0] + "-";
        return Exact(preferred) ?? Exact(system)
            ?? codes.FirstOrDefault(x => x.StartsWith(language, StringComparison.OrdinalIgnoreCase)) ?? Fallback;
    }

    public static string T(string key) => current.GetValueOrDefault(key) ?? All[Fallback].GetValueOrDefault(key) ?? key;

    public static string T(string key, params object?[] args) => string.Format(T(key), args);

    // RegionInfo берёт язык из настроек системы, поэтому спрашиваем ICU из Windows напрямую
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("icu")]
    static extern int uloc_getDisplayCountry([MarshalAs(UnmanagedType.LPStr)] string locale,
        [MarshalAs(UnmanagedType.LPStr)] string inLocale, [Out] ushort[] name, int capacity, ref int error);

    public static string Country(string code)
    {
        try
        {
            var buffer = new ushort[128];
            var error = 0;
            var length = uloc_getDisplayCountry("_" + code, Code.Replace('-', '_'), buffer, buffer.Length, ref error);
            if (error <= 0 && length > 0 && length <= buffer.Length)
                return new string(buffer.Take(length).Select(c => (char)c).ToArray());
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        try { return new RegionInfo(code).DisplayName; }
        catch (ArgumentException) { return code; }
    }
}
