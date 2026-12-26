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
    public string JitterText => Speed is > 0 ? $"±{Jitter:0} мс" : "";
    public string LossText => Speed is null ? "" : $"{Loss:0}%";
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
        Title = "LoopDNS 1.1.2 — PsyGioX";
        // заголовок окна следует теме Windows, остальное WinUI переключает сам
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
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

    string sortKey = "score";
    bool descending;

    void Sort_Click(object sender, RoutedEventArgs e)
    {
        var key = (string)((Button)sender).Tag;
        descending = key == sortKey && !descending;
        sortKey = key;
        Show();
    }

    List<Server> Sort(List<Server> view)
    {
        foreach (var b in Header.Children.OfType<Button>())
        {
            var text = ((string)b.Content).TrimEnd(' ', '▲', '▼');
            b.Content = (string)b.Tag == sortKey ? text + (descending ? " ▼" : " ▲") : text;
        }
        Func<Server, string>? textKey = sortKey switch
        {
            "name" => s => s.Name, "country" => s => s.CountryName, "address" => s => s.Address, _ => null
        };
        if (textKey != null)
            return (descending ? view.OrderByDescending(textKey) : view.OrderBy(textKey)).ToList();
        Func<Server, double?> number = sortKey switch
        {
            "ping" => s => s.Ping >= 0 ? s.Ping : null,
            "speed" => s => s.Speed > 0 ? s.Speed : null,
            "jitter" => s => s.Speed > 0 ? s.Jitter : null,
            "loss" => s => s.Speed != null ? s.Loss : null,
            _ => s => s.Speed > 0 ? s.Score : null
        };
        // серверы без результата всегда внизу
        var known = view.OrderBy(s => number(s) == null);
        return (descending ? known.ThenByDescending(number) : known.ThenBy(number)).ToList();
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
        List.ItemsSource = Sort(view);
        var sorted = view.OrderBy(s => s.Score).ToList();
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

    void List_DoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        // только по строке: двойной клик по пустому месту ничего не применяет
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not Server server) return;
        List.SelectedItem = server;
        Apply_Click(sender, e);
    }

    async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var s = List.SelectedItem as Server ?? (List.ItemsSource as List<Server>)?.Where(x => x.Speed > 0).MinBy(x => x.Score);
        if (s == null || !System.Net.IPAddress.TryParse(s.Ip, out var ip)) { Stats.Text = "Выберите сервер с IP-адресом."; return; }
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = $"Применить {s.Name} ({ip})?",
            Content = s.Trusted ? "Текущие настройки будут сохранены." : "Внимание: это непроверенный сервер из открытого каталога. Его владелец увидит ваши запросы и может подменять ответы.",
            PrimaryButtonText = "Применить", CloseButtonText = "Отмена", DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await Run("Применение DNS", log => Network.Apply(ip, log));
    }

    async void Restore_Click(object sender, RoutedEventArgs e) => await Run("Возврат настроек", Network.Restore);
    async void Reset_Click(object sender, RoutedEventArgs e) => await Run("Автоматический DNS", Network.Auto);

    bool busy;
    async Task Run(string title, Func<Action<string>, Task<string>> action)
    {
        if (busy) return;
        busy = true;
        var ring = new ProgressRing { IsActive = true };
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var panel = new StackPanel { Spacing = 12, MinWidth = 380 };
        panel.Children.Add(ring);
        panel.Children.Add(text);
        var dialog = new ContentDialog { XamlRoot = Content.XamlRoot, Title = title, Content = new ScrollViewer { Content = panel, MaxHeight = 320 } };
        // пока идёт операция, окно не закрывается даже по Esc
        dialog.Closing += (_, args) => args.Cancel = busy;
        var shown = dialog.ShowAsync();
        void Log(string line) => text.Text += line + "\n";
        try
        {
            var result = await action(Log);
            Log("\n" + result);
            Stats.Text = result;
        }
        catch (Exception ex) { Log("Ошибка: " + ex.Message); }
        finally
        {
            busy = false;
            ring.IsActive = false;
            ring.Visibility = Visibility.Collapsed;
            dialog.CloseButtonText = "Закрыть";
        }
        await shown;
    }

    void Copy_Click(object sender, RoutedEventArgs e)
    {
        var s = List.SelectedItem as Server ?? (List.ItemsSource as List<Server>)?.Where(x => x.Speed > 0).MinBy(x => x.Score);
        if (s == null) return;
        var data = new DataPackage();
        data.SetText(s.Address);
        Clipboard.SetContent(data);
    }
}
