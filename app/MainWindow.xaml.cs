// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
namespace LoopDNS;

public sealed class Server(string name, string code, string ip, string doh, string tags, bool trusted) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Trusted => trusted;
    public string Name => name;
    public string Code => code;
    public string Ip => ip;
    public string Doh => doh;
    public string CountryName { get; } = Country(code);
    public bool Has(string tag) => tag == "" || tags.Split(' ').Contains(tag);
    public double Jitter, Loss;
    public double Score => Speed is > 0 ? Speed.Value + Jitter + Loss * 10 : double.MaxValue;
    public string Quality => Speed is > 0 ? $"±{Jitter:0} мс, потери {Loss:0}%" : "";
    public bool UseDoh;
    public double? Ping, Speed;
    public string Address => UseDoh ? doh : ip;
    public string PingText => Format(Ping);
    public string SpeedText => Format(Speed);
    public double Bar => Speed is > 0 ? Math.Min(Speed.Value, 300) : 0;
    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
    static string Format(double? v) => v is null ? "" : v < 0 ? "нет" : $"{v:0} мс";
    static string Country(string c)
    {
        try { return c.Length == 2 ? new RegionInfo(c).DisplayName : "Глобальные"; }
        catch (ArgumentException) { return c; }
    }
}

public sealed partial class MainWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_ping([MarshalAs(UnmanagedType.LPUTF8Str)] string s);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_dns([MarshalAs(UnmanagedType.LPUTF8Str)] string s, [MarshalAs(UnmanagedType.LPUTF8Str)] string d);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_doh([MarshalAs(UnmanagedType.LPUTF8Str)] string s, [MarshalAs(UnmanagedType.LPUTF8Str)] string d);

    static readonly string[] Tags = ["", "gaming", "privacy", "adblock", "family", "security"];
    static readonly string[] GameDomains = ["store.steampowered.com", "epicgames.com", "battle.net", "riotgames.com", "xboxlive.com", "playstation.com"];
    static readonly string[] CommonDomains = ["example.com", "google.com", "wikipedia.org"];

    static (double Speed, double Jitter, double Loss) Measure(Server s, string[] domains)
    {
        var ok = new List<double>();
        var total = 0;
        foreach (var d in domains)
        {
            total++;
            var ms = s.UseDoh ? ld_doh(s.Doh, d) : ld_dns(s.Ip, d);
            if (ms >= 0) ok.Add(ms);
            else if (ok.Count == 0 && total == 2) break; // мёртвый сервер
        }
        if (ok.Count == 0) return (-1, 0, 100);
        var avg = ok.Average();
        return (avg, ok.Average(x => Math.Abs(x - avg)), 100.0 * (total - ok.Count) / total);
    }

    const string All = "Все страны";
    readonly List<Server> servers;
    CancellationTokenSource? cts;
    bool ready;
    int tested;

    public MainWindow()
    {
        InitializeComponent();
        Title = "LoopDNS — PsyGioX";
        servers = Load("providers.csv", true).Concat(Load("catalog.csv", false)).ToList();
        Country.ItemsSource = servers.Select(s => s.CountryName).Distinct().Order().Prepend(All).ToList();
        Country.SelectedIndex = 0;
        ready = true;
        Show();
    }

    static IEnumerable<Server> Load(string file, bool trusted)
    {
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path)) yield break;
        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split(',');
            if (p.Length < 4 || line.StartsWith('#') || line.StartsWith("name,")) continue;
            if (!trusted && !IsPublic(p[2])) continue;
            yield return new Server(p[0].Length > 60 ? p[0][..60] : p[0], p[1], p[2], trusted ? p[3] : "", trusted && p.Length > 4 ? p[4] : "", trusted);
        }
    }

    static bool IsPublic(string text)
    {
        if (!System.Net.IPAddress.TryParse(text, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127));
    }

    void Filter(object sender, SelectionChangedEventArgs e) => Show();
    void Search_Changed(object sender, TextChangedEventArgs e) => Show();

    void Show()
    {
        if (!ready) return;
        var doh = Mode.SelectedIndex == 1;
        var country = (string)Country.SelectedItem;
        var q = Search.Text.Trim();
        var tag = Tags[Purpose.SelectedIndex];
        var view = servers.Where(s => (doh ? s.Doh : s.Ip) != ""
            && s.Has(tag)
            && (country == All || s.CountryName == country)
            && (s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (doh ? s.Doh : s.Ip).Contains(q))).ToList();
        foreach (var s in view)
        {
            if (s.UseDoh != doh) { s.UseDoh = doh; s.Speed = s.Ping = null; }
            if (tested != Purpose.SelectedIndex) s.Speed = s.Ping = null;
            s.Refresh();
        }
        var sorted = view.OrderBy(s => s.Score).ToList();
        List.ItemsSource = sorted;
        var good = sorted.Where(s => s.Speed > 0).ToList();
        Best.Text = good.Count > 0 ? $"Самый быстрый: {good[0].Name}, {good[0].SpeedText}" : "Нажмите «Проверить»";
        Stats.Text = $"Серверов: {view.Count}. Ответили: {good.Count}." +
            (good.Count > 0 ? $" Медиана: {good[good.Count / 2].Speed:0} мс." : "");
    }

    async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { cts.Cancel(); return; }
        cts = new();
        tested = Purpose.SelectedIndex;
        var domains = Tags[tested] == "gaming" ? GameDomains : CommonDomains;
        var token = cts.Token;
        var items = (List<Server>)List.ItemsSource;
        Start.Content = "Стоп";
        Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = false;
        Progress.Maximum = items.Count;
        Progress.Value = 0;
        try
        {
            await Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = token }, async (s, _) =>
            {
                var (ping, m) = await Task.Factory.StartNew(() =>
                    (s.Ip == "" ? -1 : ld_ping(s.Ip), Measure(s, domains)), TaskCreationOptions.LongRunning);
                DispatcherQueue.TryEnqueue(() => { s.Ping = ping; (s.Speed, s.Jitter, s.Loss) = m; s.Refresh(); Progress.Value++; });
            });
        }
        catch (OperationCanceledException) { }
        cts = null;
        Start.Content = "Проверить";
        Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = true;
        DispatcherQueue.TryEnqueue(Show);
    }

    async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var s = List.SelectedItem as Server ?? (List.ItemsSource as List<Server>)?.FirstOrDefault(x => x.Speed > 0);
        if (s == null || !System.Net.IPAddress.TryParse(s.Ip, out var ip)) { Stats.Text = "Выберите сервер с IP-адресом."; return; }
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = $"Применить {s.Name} ({ip})?",
            Content = s.Trusted ? "Текущие настройки будут сохранены." : "Внимание: это непроверенный сервер из открытого каталога. Его владелец увидит ваши запросы и может подменять ответы.",
            PrimaryButtonText = "Применить", CloseButtonText = "Отмена", DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await Run(() => Network.Apply(ip));
    }

    async void Restore_Click(object sender, RoutedEventArgs e) => await Run(Network.Restore);
    async void Reset_Click(object sender, RoutedEventArgs e) => await Run(Network.Auto);

    bool busy;
    async Task Run(Func<Task<string>> action)
    {
        if (busy) return;
        busy = true;
        try { Stats.Text = await action(); }
        catch (Exception ex) { Stats.Text = "Ошибка: " + ex.Message; }
        finally { busy = false; }
    }

    void Copy_Click(object sender, RoutedEventArgs e)
    {
        var s = List.SelectedItem as Server ?? (List.ItemsSource as List<Server>)?.FirstOrDefault(x => x.Speed > 0);
        if (s == null) return;
        var data = new DataPackage();
        data.SetText(s.Address);
        Clipboard.SetContent(data);
    }
}
