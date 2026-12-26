// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
namespace LoopDNS;

public sealed partial class MainWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_ping([MarshalAs(UnmanagedType.LPUTF8Str)] string s);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_dns([MarshalAs(UnmanagedType.LPUTF8Str)] string s, [MarshalAs(UnmanagedType.LPUTF8Str)] string d);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport("loopdns_core")] static extern double ld_doh([MarshalAs(UnmanagedType.LPUTF8Str)] string s, [MarshalAs(UnmanagedType.LPUTF8Str)] string d);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);

    static readonly string[] Tags = ["", "gaming", "privacy", "adblock", "family", "security", "favorite"];
    static readonly string[] SortKeys = ["score", "name", "address", "ping", "speed", "jitter", "loss"];
    static readonly string[] GameDomains = ["store.steampowered.com", "epicgames.com", "battle.net", "riotgames.com", "xboxlive.com", "playstation.com"];
    static readonly string[] CommonDomains = ["example.com", "google.com", "wikipedia.org"];
    const string All = "Все страны";
    const string Profile = "https://github.com/PsyGioX";

    readonly List<Server> servers;
    readonly HashSet<string> favorites = Storage.ReadFavorites();
    readonly Dictionary<string, string> settings = Storage.ReadSettings();
    CancellationTokenSource? cts;
    string routerNote = "";
    string sortKey = "score";
    bool descending, ready, compact, dialogOpen, busy;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"LoopDNS {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} — PsyGioX";
        // заголовок окна следует теме Windows, остальное WinUI переключает сам
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        FitWindow();
        servers = Load("providers.csv", true).Concat(Load("catalog.csv", false))
            .Concat(Storage.ReadCustom().Select(FromEntry)).ToList();
        foreach (var s in servers) s.Favorite = favorites.Contains(s.Key);
        AddNetworkServers();
        List.ItemTemplate = (DataTemplate)Root.Resources["WideRow"];
        Order.SelectedIndex = 0;
        FillCountries();
        LoadSettings();
        ready = true;
        Render();
        SelectRemembered();
        Closed += (_, _) => SaveSettings();
    }

    string Setting(string key) => settings.GetValueOrDefault(key, "");

    void LoadSettings()
    {
        int Index(string key, int count) => int.TryParse(Setting(key), out var i) && i >= 0 && i < count ? i : 0;
        Mode.SelectedIndex = Index("mode", 2);
        Purpose.SelectedIndex = Index("purpose", Tags.Length);
        Order.SelectedIndex = Index("sort", SortKeys.Length);
        sortKey = SortKeys[Order.SelectedIndex];
        descending = Setting("descending") == "1";
        if (Country.ItemsSource is List<string> countries)
            Country.SelectedIndex = Math.Max(0, countries.IndexOf(Setting("country")));
    }

    void SaveSettings()
    {
        settings["mode"] = $"{Mode.SelectedIndex}";
        settings["purpose"] = $"{Purpose.SelectedIndex}";
        settings["sort"] = $"{Array.IndexOf(SortKeys, sortKey)}";
        settings["descending"] = descending ? "1" : "0";
        settings["country"] = Country.SelectedItem as string ?? All;
        if (List.SelectedItem is Server s) settings["selected"] = s.Key;
        Save(() => Storage.WriteSettings(settings));
    }

    // сначала тот сервер, что стоит в системе, иначе выбранный в прошлый раз
    void SelectRemembered()
    {
        if (List.ItemsSource is not List<Server> items) return;
        var s = items.FirstOrDefault(x => x.InUse || x.IsCurrent) ?? items.FirstOrDefault(x => x.Key == Setting("selected"));
        if (s == null) return;
        List.SelectedItem = s;
        // прокрутка возможна только после того, как список отрисован
        DispatcherQueue.TryEnqueue(() => List.ScrollIntoView(s));
    }

    // размер задаётся в физических пикселях, поэтому учитываем масштаб экрана
    void FitWindow()
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int Px(double v, int max) => Math.Min((int)(v * scale), max);
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Px(520, area.Width);
            p.PreferredMinimumHeight = Px(560, area.Height);
        }
        AppWindow.Resize(new(Px(1180, area.Width), Px(780, area.Height)));
    }

    void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // низкое окно: прячем крупные цифры, чтобы таблице хватило места
        Tiles.Visibility = e.NewSize.Height < 640 ? Visibility.Collapsed : Visibility.Visible;
        var narrow = e.NewSize.Width < 960;
        if (narrow == compact) return;
        compact = narrow;
        List.ItemTemplate = (DataTemplate)Root.Resources[compact ? "CompactRow" : "WideRow"];
        Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    static IEnumerable<Server> Load(string file, bool trusted)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", file);
        if (!File.Exists(path)) yield break;
        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split(',');
            if (p.Length < 4 || line.StartsWith('#') || line.StartsWith("name,")) continue;
            if (!trusted && !IsPublic(p[2])) continue;
            yield return new Server(p[0].Length > 60 ? p[0][..60] : p[0], p[1], p[2],
                trusted && p.Length > 5 ? p[5] : "", trusted ? p[3] : "", trusted && p.Length > 4 ? p[4] : "", trusted);
        }
    }

    static Server FromEntry(Storage.Entry e) => new(e.Name, "", e.Ip, e.Ip2, e.Doh, "custom", false);

    static bool IsPublic(string text)
    {
        if (!IPAddress.TryParse(text, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127));
    }

    static List<NetworkInterface> Adapters() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up
            && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
            && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();

    // DNS, полученный по DHCP, хранится в реестре, даже если вручную задан другой
    static List<IPAddress> DhcpDns() => Adapters().SelectMany(n =>
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{Guid.Parse(n.Id):B}");
        return ((key?.GetValue("DhcpNameServer") as string) ?? "").Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
    }).Where(Storage.IsIPv4).Distinct().Select(IPAddress.Parse).ToList();

    string providerName = "";

    // отмечаем то, чем пользуетесь сейчас; адреса роутера в список не попадают
    void AddNetworkServers()
    {
        servers.RemoveAll(s => s.IsVirtual);
        foreach (var s in servers) s.InUse = false;
        var current = Adapters().SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString()).Distinct().ToList();
        var dhcp = DhcpDns().Where(a => !Provider.IsPrivate(a)).Select(a => a.ToString()).ToList();
        var owner = providerName == "" ? "провайдера" : providerName;
        routerNote = "";
        if (current.Count > 0 && Provider.IsPrivate(IPAddress.Parse(current[0])))
            routerNote = $"Сейчас DNS выдаёт ваша сеть ({current[0]}).";
        else if (current.Count > 0)
        {
            // известный сервер отмечаем на месте, чтобы не было двух одинаковых строк
            var known = servers.Where(s => s.Ip == current[0])
                .OrderByDescending(s => s.Key == Setting("applied")).ThenByDescending(s => s.Trusted).FirstOrDefault();
            if (known != null) known.InUse = true;
            else
            {
                var name = dhcp.Contains(current[0]) ? $"Текущий DNS (от {owner})" : "Ваш текущий DNS";
                servers.Insert(0, new Server(name, "", current[0], current.ElementAtOrDefault(1) ?? "", "", "current", true));
            }
        }
        // DNS провайдера добавляем, только если его ещё нет в списке
        if (dhcp.Count > 0 && !current.Contains(dhcp[0]) && servers.All(s => s.Ip != dhcp[0]))
            servers.Insert(0, new Server($"DNS {owner}", "", dhcp[0], dhcp.ElementAtOrDefault(1) ?? "", "", "isp", true));
    }

    async void Provider_Click(object sender, RoutedEventArgs e)
    {
        ProviderButton.IsEnabled = false;
        Status.Text = "Определяю провайдера…";
        try
        {
            var dhcp = DhcpDns();
            var report = await Provider.Detect(dhcp.FirstOrDefault());
            Status.Text = report.You is { } you ? "Провайдер: " + you.Name : "Провайдера определить не удалось.";
            if (report.You != null)
            {
                providerName = report.You.Name;
                // во время проверки список не перестраиваем
                if (cts == null) { AddNetworkServers(); Render(); }
            }
            await Show(new ContentDialog
            {
                Title = "Мой провайдер", CloseButtonText = "Закрыть",
                Content = new ScrollViewer { Content = new TextBlock { Text = Provider.Describe(report, dhcp), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } }
            });
        }
        catch (Exception ex) { Status.Text = "Не удалось определить провайдера: " + ex.Message; }
        finally { ProviderButton.IsEnabled = true; }
    }

    void FillCountries()
    {
        var selected = Country.SelectedItem as string;
        var list = servers.Where(s => !s.IsVirtual).Select(s => s.CountryName).Distinct().Order().Prepend(All).ToList();
        Country.ItemsSource = list;
        Country.SelectedIndex = Math.Max(0, list.IndexOf(selected ?? All));
    }

    bool GamingMode => Tags[Purpose.SelectedIndex] == "gaming";

    List<Server> Filtered()
    {
        var doh = Mode.SelectedIndex == 1;
        var country = Country.SelectedItem as string ?? All;
        var q = Search.Text.Trim();
        var tag = Tags[Purpose.SelectedIndex];
        return servers.Where(s => (doh ? s.Doh : s.Ip) != ""
            && (s.IsPinned || ((tag == "favorite" ? s.Favorite : s.Has(tag)) && (country == All || s.CountryName == country)))
            && (s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (doh ? s.Doh : s.Ip).Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    List<Server> Sort(List<Server> view)
    {
        foreach (var b in Header.Children.OfType<Button>())
        {
            var text = ((string)b.Content).TrimEnd(' ', '▲', '▼');
            b.Content = (string)b.Tag == sortKey ? text + (descending ? " ▼" : " ▲") : text;
        }
        Func<Server, string>? textKey = sortKey switch { "name" => s => s.Name, "address" => s => s.Address, _ => null };
        if (textKey != null)
            return (descending ? view.OrderByDescending(textKey) : view.OrderBy(textKey)).ToList();
        Func<Server, double?> number = sortKey switch
        {
            "ping" => s => s.PingMs,
            "speed" => s => s.Speed,
            "jitter" => s => s.Jitter,
            "loss" => s => s.Loss,
            _ => s => s.Score
        };
        // серверы без результата всегда внизу
        var known = view.OrderBy(s => number(s) == null);
        return (descending ? known.ThenByDescending(number) : known.ThenBy(number)).ToList();
    }

    void Sort_Click(object sender, RoutedEventArgs e)
    {
        var key = (string)((Button)sender).Tag;
        descending = key == sortKey && !descending;
        sortKey = key;
        Order.SelectedIndex = Array.IndexOf(SortKeys, key);
        Render();
    }

    void Order_Changed(object sender, SelectionChangedEventArgs e)
    {
        var key = SortKeys[Math.Max(0, Order.SelectedIndex)];
        if (key == sortKey) return;
        sortKey = key;
        descending = false;
        Render();
    }

    void Search_Shortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e)
    {
        Search.Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    void Filter(object sender, SelectionChangedEventArgs e) => Render();
    void Search_Changed(object sender, TextChangedEventArgs e) => Render();

    void Render()
    {
        if (!ready) return;
        var doh = Mode.SelectedIndex == 1;
        var view = Filtered();
        foreach (var s in view)
        {
            // другой протокол или другой набор проверки: старые цифры не годятся
            if (s.UseDoh != doh || (s.GamingResult is { } g && g != GamingMode)) s.Clear();
            s.UseDoh = doh;
            s.Refresh();
        }
        var selected = List.SelectedItem;
        var sorted = Sort(view);
        List.ItemsSource = sorted;
        if (selected is Server keep && sorted.Contains(keep)) List.SelectedItem = keep;
        Empty.Visibility = view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary(view);
    }

    void Summary(List<Server> view)
    {
        var good = view.Where(s => s.Works).OrderBy(s => s.Score).ToList();
        var best = good.FirstOrDefault();
        Best.Text = best != null ? $"Лучший: {best.Name}. {best.Rating}"
            : GamingMode ? "Нажмите «Проверить»: измерим пинг, джиттер и потери" : "Нажмите «Проверить», чтобы найти быстрый DNS";
        TilePing.Text = best?.PingText ?? "—";
        TileJitter.Text = best?.JitterText ?? "—";
        TileLoss.Text = best?.LossText ?? "—";
        TileSpeed.Text = best?.SpeedText ?? "—";
        ApplyBest.IsEnabled = best != null;
        var text = $"Серверов: {view.Count}. Ответили: {good.Count}.";
        var mine = good.FirstOrDefault(s => s.IsCurrent || s.InUse);
        if (mine != null && best != null && best != mine && mine.Speed > best.Speed)
            text += $" Лучший отвечает на {mine.Speed - best.Speed:0} мс быстрее вашего текущего.";
        if (good.Any(s => s.Ping == null)) text += " * — пинг закрыт, значение измерено по DNS-запросам.";
        if (GamingMode) text += " Цифры относятся к DNS-серверу, а не к игровому матчу.";
        if (routerNote != "") text += " " + routerNote;
        Stats.Text = text;
    }

    async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { cts.Cancel(); return; }
        if (List.ItemsSource is List<Server> items) await Check(items.ToList());
    }

    async Task Check(List<Server> items)
    {
        if (cts != null || items.Count == 0) return;
        using var source = cts = new CancellationTokenSource();
        var token = source.Token;
        var gaming = GamingMode;
        var domains = gaming ? GameDomains : CommonDomains;
        Start.Content = "Стоп";
        Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = false;
        Progress.Opacity = 1;
        Progress.Maximum = items.Count;
        Progress.Value = 0;
        foreach (var s in items) { s.Clear(); s.Refresh(); }
        try
        {
            // в игровом режиме серверов мало и замеры идут по нескольку, чтобы не искажать джиттер
            var options = new ParallelOptions { MaxDegreeOfParallelism = gaming ? 4 : 32, CancellationToken = token };
            await Parallel.ForEachAsync(items, options, async (s, ct) =>
            {
                var (ping, answer) = await Task.Factory.StartNew(() =>
                {
                    var p = s.Ip == "" ? null : Probe.Ping(() => ld_ping(s.Ip), gaming ? 20 : 3, gaming ? 100 : 0, ct);
                    var a = Probe.Dns(d => s.UseDoh ? ld_doh(s.Doh, d) : ld_dns(s.Ip, d), domains, gaming ? 3 : 1, ct);
                    return (p, a);
                }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (token.IsCancellationRequested) return;
                    (s.Ping, s.Answer, s.GamingResult) = (ping, answer, gaming);
                    s.Refresh();
                    Progress.Value++;
                    Status.Text = $"Проверено {Progress.Value:0} из {items.Count}";
                });
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is DllNotFoundException or AggregateException) { Status.Text = "Проверка не удалась: " + ex.Message; }
        // ждём, пока очередь интерфейса примет последние результаты
        DispatcherQueue.TryEnqueue(() =>
        {
            Status.Text = token.IsCancellationRequested ? "Проверка остановлена." : $"Проверка завершена: {DateTime.Now:HH:mm}.";
            cts = null;
            Start.Content = "Проверить";
            Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = true;
            Progress.Opacity = 0;
            Render();
        });
    }

    Server? BestShown() => (List.ItemsSource as List<Server>)?.Where(x => x.Works).MinBy(x => x.Score);

    // строка под указателем; null для пустого места
    static Server? RowOf(object source) => source is ListViewItem item ? item.Content as Server : (source as FrameworkElement)?.DataContext as Server;

    void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        // двойной клик по звёздочке не должен применять сервер
        for (var d = e.OriginalSource as DependencyObject; d != null && d != List; d = VisualTreeHelper.GetParent(d))
            if (d is ButtonBase) return;
        if (RowOf(e.OriginalSource) is not { } server) return;
        List.SelectedItem = server;
        Apply_Click(sender, e);
    }

    void List_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (RowOf(e.OriginalSource) is not { } s) return;
        List.SelectedItem = s;
        var menu = new MenuFlyout();
        void Item(string text, Action action, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Item("Применить в Windows", () => Apply_Click(List, new()), s.Ip != "" && !s.IsCurrent);
        Item("Проверить только этот", async () => await Check([s]), cts == null);
        Item("Подробности", async () => await Details(s));
        menu.Items.Add(new MenuFlyoutSeparator());
        Item("Копировать IP", () => Copy(s.Ip2 == "" ? s.Ip : $"{s.Ip}, {s.Ip2}"), s.Ip != "");
        Item("Копировать ссылку DoH", () => Copy(s.Doh), s.Doh != "");
        Item(s.Favorite ? "Убрать из избранного" : "В избранное", () => Toggle(s), !s.IsVirtual);
        if (s.IsCustom) Item("Удалить сервер", () => Remove(s), cts == null);
        if (e.TryGetPosition(List, out var point)) menu.ShowAt(List, new FlyoutShowOptions { Position = point });
        else menu.ShowAt((FrameworkElement)e.OriginalSource);
        e.Handled = true;
    }

    void Copy(string text)
    {
        var data = new DataPackage();
        data.SetText(text);
        Clipboard.SetContent(data);
        Status.Text = "Скопировано: " + text;
    }

    void Star_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is Server s && !s.IsVirtual) Toggle(s);
    }

    void Toggle(Server s)
    {
        s.Favorite = !s.Favorite;
        if (s.Favorite) favorites.Add(s.Key); else favorites.Remove(s.Key);
        Save(() => Storage.WriteFavorites(favorites));
        if (Tags[Purpose.SelectedIndex] == "favorite") Render(); else s.Refresh();
    }

    void Save(Action write)
    {
        try { write(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = "Не удалось сохранить: " + ex.Message; }
    }

    // WinUI разрешает только один диалог одновременно
    async Task<ContentDialogResult> Show(ContentDialog dialog)
    {
        if (dialogOpen) return ContentDialogResult.None;
        dialogOpen = true;
        dialog.XamlRoot = Content.XamlRoot;
        try { return await dialog.ShowAsync(); }
        finally { dialogOpen = false; }
    }

    async Task Details(Server s)
    {
        var lines = new List<string> { $"Адрес: {(s.Ip == "" ? "нет" : s.Ip)}" };
        if (s.Ip2 != "") lines.Add($"Запасной: {s.Ip2}");
        if (s.Doh != "") lines.Add($"DoH: {s.Doh}");
        lines.Add("");
        if (s.Answer == null) lines.Add("Сервер ещё не проверен.");
        else
        {
            lines.Add(s.Ping is { } p
                ? $"Пинг: {p.Avg:0} мс (от {p.Min:0} до {p.Max:0})\nДжиттер пинга: {p.Jitter:0.0} мс\nПотери пакетов: {p.Loss:0}%"
                : "Пинг: сервер не отвечает на ICMP.");
            lines.Add(s.Works ? $"Ответ DNS: {s.Answer.Avg:0} мс\nДжиттер ответов: {s.Answer.Jitter:0.0} мс\nЗапросы без ответа: {s.Answer.Loss:0}%" : "DNS-запросы остались без ответа.");
            lines.Add($"Оценка: {s.Rating}" + (s.Gaming ? " (для игр)" : ""));
        }
        await Show(new ContentDialog
        {
            Title = s.Name, CloseButtonText = "Закрыть",
            Content = new ScrollViewer { Content = new TextBlock { Text = string.Join("\n", lines), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } }
        });
    }

    async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { Status.Text = "Дождитесь конца проверки или остановите её."; return; }
        TextBox Box(string header, string hint) => new() { Header = header, PlaceholderText = hint };
        var name = Box("Название", "Мой DNS");
        var ip = Box("Основной IPv4", "9.9.9.9");
        var ip2 = Box("Запасной IPv4 (необязательно)", "149.112.112.112");
        var doh = Box("Ссылка DoH (необязательно)", "https://dns.example.com/dns-query");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 8 };
        foreach (var c in new UIElement[] { name, ip, ip2, doh, error }) panel.Children.Add(c);
        var dialog = new ContentDialog
        {
            Title = "Свой сервер", Content = new ScrollViewer { Content = panel },
            PrimaryButtonText = "Добавить", CloseButtonText = "Отмена", DefaultButton = ContentDialogButton.Primary
        };
        Storage.Entry Read() => new(name.Text.Trim(), ip.Text.Trim(), ip2.Text.Trim(), doh.Text.Trim());
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var problem = Storage.Validate(Read());
            if (problem == null) return;
            error.Text = problem;
            args.Cancel = true;
        };
        if (await Show(dialog) != ContentDialogResult.Primary) return;
        var server = FromEntry(Read());
        server.Favorite = true;
        servers.Add(server);
        favorites.Add(server.Key);
        Save(() => { Storage.WriteCustom(Storage.ReadCustom().Append(Read())); Storage.WriteFavorites(favorites); });
        FillCountries();
        Render();
    }

    void Remove(Server s)
    {
        servers.Remove(s);
        favorites.Remove(s.Key);
        Save(() =>
        {
            Storage.WriteCustom(Storage.ReadCustom().Where(x => FromEntry(x).Key != s.Key));
            Storage.WriteFavorites(favorites);
        });
        FillCountries();
        Render();
    }

    void Export_Click(object sender, RoutedEventArgs e)
    {
        if (List.ItemsSource is not List<Server> items || !items.Any(s => s.Answer != null)) { Status.Text = "Сначала проверьте серверы."; return; }
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LoopDNS");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"results-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            var rows = items.Where(s => s.Answer != null)
                .Select(s => string.Join(";", new[] { s.Name, s.CountryName, s.Address, s.PingText, s.SpeedText, s.JitterText, s.LossText, s.Rating }.Select(Probe.Csv)))
                .Prepend("Название;Страна;Адрес;Пинг;Ответ DNS;Джиттер;Потери;Оценка");
            // с BOM, чтобы Excel правильно прочитал кириллицу
            File.WriteAllLines(path, rows, new UTF8Encoding(true));
            Status.Text = "Сохранено: " + path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = "Не удалось сохранить: " + ex.Message; }
    }

    async void Apply_Click(object sender, RoutedEventArgs e)
    {
        // кнопка в карточке относится к лучшему серверу, остальное к выбранной строке
        var s = ReferenceEquals(sender, ApplyBest) ? BestShown() : List.SelectedItem as Server ?? BestShown();
        if (s == null || !IPAddress.TryParse(s.Ip, out var ip)) { Status.Text = "Выберите сервер с IP-адресом."; return; }
        if (s.IsCurrent) { Status.Text = "Этот DNS уже используется."; return; }
        var ips = new List<IPAddress> { ip };
        if (IPAddress.TryParse(s.Ip2, out var second)) ips.Add(second);
        var dialog = new ContentDialog
        {
            Title = $"Применить {s.Name} ({string.Join(", ", ips)})?",
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = s.Trusted ? "Текущие настройки будут сохранены." : "Внимание: это непроверенный сервер. Его владелец увидит ваши запросы и может подменять ответы." },
            PrimaryButtonText = "Применить", CloseButtonText = "Отмена", DefaultButton = ContentDialogButton.Close
        };
        if (await Show(dialog) != ContentDialogResult.Primary) return;
        // запоминаем выбор сразу: при одинаковых адресах отметится именно этот сервер
        settings["applied"] = settings["selected"] = s.Key;
        Save(() => Storage.WriteSettings(settings));
        await Run("Применение DNS", log => Network.Apply(ips, log));
    }

    async void Restore_Click(object sender, RoutedEventArgs e) => await Run("Возврат настроек", Network.Restore);
    async void Reset_Click(object sender, RoutedEventArgs e) => await Run("Автоматический DNS", Network.Auto);
    async void Flush_Click(object sender, RoutedEventArgs e) => await Run("Очистка кэша DNS", Network.Flush);

    // через explorer, чтобы браузер не открылся с правами администратора
    void GitHub_Click(object sender, RoutedEventArgs e)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(explorer, Profile)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { Copy(Profile); }
    }

    async Task Run(string title, Func<Action<string>, Task<string>> action)
    {
        if (busy || dialogOpen) return;
        busy = true;
        var ring = new ProgressRing { IsActive = true };
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(ring);
        panel.Children.Add(text);
        var dialog = new ContentDialog { Title = title, Content = new ScrollViewer { Content = panel, MaxHeight = 320 } };
        // пока идёт операция, окно не закрывается даже по Esc
        dialog.Closing += (_, args) => args.Cancel = busy;
        var shown = Show(dialog);
        void Log(string line) => text.Text += line + "\n";
        try
        {
            var result = await action(Log);
            Log("\n" + result);
            Status.Text = result;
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
        if (cts == null) { AddNetworkServers(); Render(); SelectRemembered(); }
    }
}
