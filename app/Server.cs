// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
namespace LoopDNS;

public sealed class Server(string name, string code, string ip, string ip2, string doh, string tags, bool trusted) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Trusted => trusted;
    public string Name => name;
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
    public string CountryName { get; } = tags is "current" or "isp" ? "Ваша сеть" : tags == "custom" ? "Мои серверы" : Country(code);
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
    public string Subtitle => CountryName + (IsCurrent || InUse ? " · используется сейчас" : "");
    public string Star => Favorite ? "\uE735" : "\uE734";
    public string PingText => Answer is null ? "—" : Ping is null ? "нет" : $"{Ping.Avg:0} мс";
    public string SpeedText => Answer is null ? "—" : Works ? $"{Answer.Avg:0} мс" : "нет";
    // звёздочка: значение получено по DNS, а не по пингу
    string Mark => Ping is null ? "*" : "";
    public string JitterText => Jitter is { } j ? $"{j:0} мс{Mark}" : "—";
    public string LossText => Loss is { } l ? $"{l:0}%{Mark}" : "—";
    public string Rating => Answer is null ? "Не проверен" : Grade switch { 3 => "Отлично", 2 => "Хорошо", 1 => "Средне", 0 => "Слабо", _ => "Не отвечает" };
    public Brush RatingBrush => Answer is null ? Neutral : Grade switch { 3 or 2 => Good, 1 => Fair, _ => Bad };
    public string Metrics => Answer is null ? Address : $"пинг {PingText}, ответ {SpeedText}, джиттер {JitterText}, потери {LossText}";

    static readonly Brush Good = Solid(0x2E, 0x9E, 0x5B), Fair = Solid(0xC2, 0x7C, 0x0E), Bad = Solid(0xD4, 0x50, 0x4C), Neutral = Solid(0x80, 0x80, 0x80);
    static SolidColorBrush Solid(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));

    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
    static string Country(string c)
    {
        try { return c.Length == 2 ? new RegionInfo(c).DisplayName : "Глобальные"; }
        catch (ArgumentException) { return c; }
    }
}
