// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using static LoopDNS.Loc;
namespace LoopDNS;

/// чем спрашиваем сервер; порядок совпадает со списком «Режим»
public enum Protocol { V4, Doh, V6 }

public sealed class Server(string name, string code, string ip, string ip2, string doh, string tags, bool trusted,
    string ip6 = "", string ip62 = "") : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Trusted => trusted;
    // у строк из настроек сети подпись переводится, а name служит постоянным ключом
    public Func<string>? Title;
    public string Name => Title?.Invoke() ?? name;
    public string Code => code;
    public string Ip => ip;
    public string Ip2 => ip2;
    public string Ip6 => ip6;
    public string Ip62 => ip62;
    public string Doh => doh;

    /// адрес для выбранного протокола; пусто = сервер его не поддерживает
    public string AddressFor(Protocol p) => p switch { Protocol.Doh => doh, Protocol.V6 => ip6, _ => ip };
    /// IP для пинга и прямых запросов; в режиме DoH берётся IPv4
    public string HostIp => Protocol == Protocol.V6 ? ip6 : ip;
    /// все адреса для записи в Windows
    public List<string> Addresses => new[] { ip, ip2, ip6, ip62 }.Where(a => a != "").ToList();
    public bool IsCurrent => Has("current");
    public bool IsCustom => Has("custom");
    // строки, созданные из настроек сети, а не из списка серверов
    public bool IsVirtual => IsCurrent || Has("isp");
    // этот сервер сейчас стоит в Windows, отдельно для IPv4 и IPv6
    public bool InUse4, InUse6;
    public bool InUse => Protocol switch { Protocol.V6 => InUse6, Protocol.V4 => InUse4, _ => InUse4 || InUse6 };
    public bool IsPinned => IsVirtual || InUse;
    // без IPv4 в ключ входит IPv6, иначе такие серверы каталога было бы не различить
    public string Key => $"{name}|{ip}|{doh}" + (ip == "" && ip6 != "" ? "|" + ip6 : "");
    public string CountryKey { get; } = tags is "current" or "isp" ? "network" : tags == "custom" ? "custom" : code.Length == 2 ? code : "global";
    public string CountryName => CountryKey switch
    {
        "network" => T("Country.Network"),
        "custom" => T("Country.Custom"),
        "global" => T("Country.Global"),
        _ => Loc.Country(CountryKey)
    };
    public bool Has(string tag) => tag == "" || tags.Split(' ').Contains(tag);

    public Censor.Report? Censorship;
    public Brush CensorBrush => Censorship?.Level switch { Censor.Level.Green => Good, Censor.Level.Yellow => Fair, Censor.Level.Red => Bad, _ => Neutral };
    public string CensorTip => T("Censor.Level." + (Censorship?.Level ?? Censor.Level.Unknown));
    public bool Favorite;
    public Standards.Report? Modern;
    public Protocol Protocol;
    // результаты хранятся отдельно для каждого протокола и вида проверки, чтобы переключение их не стирало
    public record Snapshot(Probe.PingStats? Ping, Probe.DnsStats Answer, bool Quick);
    public Dictionary<(Protocol Protocol, bool Gaming), Snapshot> Results { get; private set; } = [];
    bool gaming;
    Snapshot? Current => Results.GetValueOrDefault((Protocol, gaming));
    // null = в этом режиме ещё не проверяли
    public Probe.PingStats? Ping => Current?.Ping;
    public Probe.DnsStats? Answer => Current?.Answer;

    /// какие результаты показывать
    public void View(Protocol protocol, bool forGaming) => (Protocol, gaming) = (protocol, forGaming);
    public void Keep(Server old) => Results = old.Results;

    // true = только быстрый отсев: по нескольким запросам оценку не ставим
    public bool Quick => Current?.Quick == true;

    public void Clear() => Results.Remove((Protocol, gaming));

    public bool Works => Answer is { Avg: >= 0 };
    public double? Speed => Works ? Answer!.Avg : null;
    public double? PingMs => Ping?.Avg;
    // потери только по DNS-запросам: многие серверы нарочно отвечают не на каждый пинг
    // джиттер для игр берём из пинга (если он открыт), в остальном из DNS-запросов
    bool PingJitter => Gaming && Ping != null;
    public double? Jitter => PingJitter ? Ping!.Jitter : Works ? Answer!.Jitter : null;
    public double? Loss => Answer?.Loss;
    public bool Gaming => gaming;
    // перепроверенные серверы всегда выше тех, что прошли только отсев
    public double? Score => !Works ? null
        : Quick ? 10_000_000 + Answer!.Loss * 10_000 + Answer.Avg
        : Probe.Rank(Grade!.Value, Probe.Score(Gaming, Answer!.Avg, PingMs, Jitter!.Value, Loss!.Value));
    int? Grade => Works ? Probe.Grade(Gaming, Answer!.Avg, PingMs, Jitter!.Value, Loss!.Value) : null;

    public string Address => AddressFor(Protocol);
    public string Subtitle => CountryName + (IsCurrent || InUse ? " · " + T("Server.InUse") : "");
    public string InfoTip => T("Info.Title");
    public string StarTip => T(Favorite ? "Favorite.Remove" : "Favorite.Add");
    public string Star => Favorite ? "\uE735" : "\uE734";
    public string PingText => Answer is null || (Quick && Works) ? "—" : Ping is null ? T("Value.No") : T("Value.Ms", Ping.Avg);
    public string SpeedText => Answer is null ? "—" : Works ? T("Value.Ms", Answer.Avg) : T("Value.No");
    // звёздочка: в игровой проверке пинг закрыт, джиттер измерен по DNS
    public bool DnsJitter => Gaming && Ping is null && Works && !Quick;
    public string JitterText => !(Quick && Works) && Jitter is { } j ? T("Value.Ms", j) + (DnsJitter ? "*" : "") : "—";
    public string LossText => Loss is { } l ? $"{l:0}%" : "—";
    public string Rating => T(Answer is null ? "Rating.Unchecked" : Quick && Works ? "Rating.Quick" : Grade switch { 3 => "Rating.Great", 2 => "Rating.Good", 1 => "Rating.Fair", 0 => "Rating.Weak", _ => "Rating.Dead" });
    public Brush RatingBrush => Answer is null || (Quick && Works) ? Neutral : Grade switch { 3 or 2 => Good, 1 => Fair, _ => Bad };
    public string Metrics => Answer is null ? Address : T("Metrics", PingText, SpeedText, JitterText, LossText);

    public static readonly Brush Good = Solid(0x2E, 0x9E, 0x5B), Fair = Solid(0xC2, 0x7C, 0x0E), Bad = Solid(0xD4, 0x50, 0x4C), Neutral = Solid(0x80, 0x80, 0x80);
    static SolidColorBrush Solid(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));

    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
}
