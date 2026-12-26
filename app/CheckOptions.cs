// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
namespace LoopDNS;

/// Настройки проверки. Файл настроек доступен пользователю, поэтому числа ограничиваются при чтении.
public record CheckOptions(int Finalists, int Pings, int GamingPings, int Rounds, int Parallel)
{
    public static readonly CheckOptions Default = new(30, 8, 20, 3, 4);

    /// ключ в settings.txt, подпись в словаре, допустимые границы
    public static readonly (string Key, string Label, int Min, int Max)[] Fields =
    [
        ("finalists", "Options.Finalists", 5, 500),
        ("pings", "Options.Pings", 3, 100),
        ("gamingPings", "Options.GamingPings", 5, 200),
        ("rounds", "Options.Rounds", 1, 10),
        ("parallel", "Options.Parallel", 1, 16)
    ];

    public int[] Values => [Finalists, Pings, GamingPings, Rounds, Parallel];

    public static CheckOptions Read(IReadOnlyDictionary<string, string> settings)
    {
        var v = Default.Values;
        for (var i = 0; i < Fields.Length; i++)
            if (int.TryParse(settings.GetValueOrDefault(Fields[i].Key), out var n)) v[i] = Math.Clamp(n, Fields[i].Min, Fields[i].Max);
        return new(v[0], v[1], v[2], v[3], v[4]);
    }
}
