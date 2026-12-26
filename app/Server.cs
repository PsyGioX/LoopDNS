// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using static LoopDNS.Loc;
namespace LoopDNS;

public sealed class Server(string name, string code, string ip, string ip2, string doh, string tags, bool trusted) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Trusted => trusted;
    // у строк из настроек сети подпись переводится, а name служит постоянным ключом
    public Func<string>? Title;
    public string Name => Title?.Invoke() ?? name;
    public string Code => code;
    public string Ip => ip;
    public string Ip2 => ip2;
    public string Doh => doh;
    public bool IsCurrent => Has("current");
    public bool IsCustom => Has("custom");
    // строки, созданные из настроек сети, а не из списка серверов
    public bool IsVirtual => IsCurrent || Has("isp");
    // этот сервер сейчас стоит в Windows
    public bool InUse;
    public bool IsPinned => IsVirtual || InUse;
    public string Key => $"{name}|{ip}|{doh}";
    public string CountryKey { get; } = tags is "current" or "isp" ? "network" : tags == "custom" ? "custom" : code.Length == 2 ? code : "global";
    public string CountryName => CountryKey switch
    {
        "network" => T("Country.Network"),
        "custom" => T("Country.Custom"),
        "global" => T("Country.Global"),
        _ => Loc.Country(CountryKey)
    };
    public bool Has(string tag) => tag == "" || tags.Split(' ').Contains(tag);

    public bool Favorite;
    public bool UseDoh;
    // результаты: null = ещё не проверяли
    public Probe.PingStats? Ping;
    public Probe.DnsStats? Answer;
    public bool? GamingResult;

    public void Clear() { Ping = null; Answer = null; GamingResult = null; }

    public bool Works => Answer is { Avg: >= 0 };
    public double? Speed => Works ? Answer!.Avg : null;
    public double? PingMs => Ping?.Avg;
    // джиттер и потери берём из пинга, а если он закрыт, то из DNS-запросов
    public double? Jitter => Ping?.Jitter ?? (Works ? Answer!.Jitter : null);
    public double? Loss => Ping?.Loss ?? Answer?.Loss;
    public bool Gaming => GamingResult == true;
    public double? Score => Works ? Probe.Score(Gaming, Answer!.Avg, PingMs, Jitter!.Value, Math.Max(Loss!.Value, Answer.Loss)) : null;
    int? Grade => Works ? Probe.Grade(Gaming, Answer!.Avg, PingMs, Jitter!.Value, Math.Max(Loss!.Value, Answer.Loss)) : null;

    public string Address => UseDoh ? doh : ip;
    public string Subtitle => CountryName + (IsCurrent || InUse ? " · " + T("Server.InUse") : "");
    public string StarTip => T(Favorite ? "Favorite.Remove" : "Favorite.Add");
    public string Star => Favorite ? "\uE735" : "\uE734";
    public string PingText => Answer is null ? "—" : Ping is null ? T("Value.No") : T("Value.Ms", Ping.Avg);
    public string SpeedText => Answer is null ? "—" : Works ? T("Value.Ms", Answer.Avg) : T("Value.No");
    // звёздочка: значение получено по DNS, а не по пингу
    string Mark => Ping is null ? "*" : "";
    public string JitterText => Jitter is { } j ? T("Value.Ms", j) + Mark : "—";
    public string LossText => Loss is { } l ? $"{l:0}%{Mark}" : "—";
    public string Rating => T(Answer is null ? "Rating.Unchecked" : Grade switch { 3 => "Rating.Great", 2 => "Rating.Good", 1 => "Rating.Fair", 0 => "Rating.Weak", _ => "Rating.Dead" });
    public Brush RatingBrush => Answer is null ? Neutral : Grade switch { 3 or 2 => Good, 1 => Fair, _ => Bad };
    public string Metrics => Answer is null ? Address : T("Metrics", PingText, SpeedText, JitterText, LossText);

    static readonly Brush Good = Solid(0x2E, 0x9E, 0x5B), Fair = Solid(0xC2, 0x7C, 0x0E), Bad = Solid(0xD4, 0x50, 0x4C), Neutral = Solid(0x80, 0x80, 0x80);
    static SolidColorBrush Solid(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));

    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
}
