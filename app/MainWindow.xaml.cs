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
using static LoopDNS.Loc;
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
    static readonly string[] SortKeys = ["score", "name", "address", "ping", "speed", "jitter", "loss", "favorite"];
    // столько верхних серверов списка проверяет пункт меню за один раз
    const int CensorBatch = 20;
    static readonly string[] GameDomains = ["store.steampowered.com", "epicgames.com", "battle.net", "riotgames.com", "xboxlive.com", "playstation.com"];
    static readonly string[] CommonDomains = ["example.com", "google.com", "wikipedia.org"];
    // коды стран в порядке списка; пустая строка = все
    List<string> countries = [""];
    const string Profile = "https://github.com/PsyGioX";

    readonly List<Server> servers;
    // закреплённый сервер и строки списка вместе: всё, что сейчас на экране
    List<Server> shown = [];
    readonly HashSet<string> favorites = Storage.ReadFavorites();
    readonly Dictionary<string, string> settings = Storage.ReadSettings();
    CancellationTokenSource? cts;
    // адрес роутера, если DNS выдаёт он; отдельно для IPv4 и IPv6
    string routerNote4 = "", routerNote6 = "";
    string sortKey = "score";
    bool descending, ready, compact, dialogOpen, busy;

    public MainWindow()
    {
        Loc.Use(Setting("lang"));
        InitializeComponent();
        ApplyTexts();
        Title = $"LoopDNS {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} — PsyGioX";
        // заголовок окна следует теме Windows, остальное WinUI переключает сам
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        FitWindow();
        servers = LoadServers();
        foreach (var s in servers) s.Favorite = favorites.Contains(s.Key);
        AddNetworkServers();
        List.ItemTemplate = Pinned.ContentTemplate = (DataTemplate)Root.Resources["WideRow"];
        Order.SelectedIndex = 0;
        FillCountries();
        LoadSettings();
        var restored = LoadResults();
        var censorship = Storage.ReadCensorship();
        foreach (var s in servers) s.Censorship = censorship.GetValueOrDefault(s.Key);
        ready = true;
        Render();
        SelectRemembered();
        if (restored is { } time) Status.Text = T("Status.Restored", time);
        // выбор записывается сразу, а не только при закрытии окна
        List.SelectionChanged += (_, _) =>
        {
            if (List.SelectedItem is not Server s || s.Key == Setting("selected")) return;
            settings["selected"] = s.Key;
            Save(() => Storage.WriteSettings(settings));
        };
        Closed += (_, _) =>
        {
            SaveSettings();
            SaveResults();
            censorCts?.Cancel();
            tuneWindow?.Close();
            systemWindow?.Close();
            foreach (var w in censorWindows.Values.ToList()) w.Close();
            foreach (var w in infoWindows.Values.ToList()) w.Close();
        };
    }

    DateTime checkedAt;

    DateTime? LoadResults()
    {
        if (Storage.ReadResults() is not { } saved) return null;
        var byKey = saved.Items.ToLookup(r => r.Key);
        var found = false;
        foreach (var s in servers)
            foreach (var r in byKey[s.Key])
            {
                s.Results[(r.Doh ? Protocol.Doh : r.V6 ? Protocol.V6 : Protocol.V4, r.Gaming)] = new(r.Ping, r.Answer, r.Quick);
                s.Modern ??= r.Modern;
                found = true;
            }
        checkedAt = saved.Time;
        return found ? saved.Time : null;
    }

    void SaveResults()
    {
        var items = servers.SelectMany(s => s.Results.Select(r =>
            new Storage.Result(s.Key, r.Key.Protocol == Protocol.Doh, r.Key.Gaming, r.Value.Quick, r.Value.Ping, r.Value.Answer, s.Modern,
                r.Key.Protocol == Protocol.V6))).ToList();
        // пустым списком прошлые результаты не затираем
        if (items.Count > 0) Save(() => Storage.WriteResults(new(checkedAt, items)));
    }

    string Setting(string key) => settings.GetValueOrDefault(key, "");

    void LoadSettings()
    {
        int Index(string key, int count) => int.TryParse(Setting(key), out var i) && i >= 0 && i < count ? i : 0;
        Mode.SelectedIndex = Index("mode", 3);
        Purpose.SelectedIndex = Index("purpose", Tags.Length);
        Order.SelectedIndex = Index("sort", SortKeys.Length);
        sortKey = SortKeys[Order.SelectedIndex];
        descending = Setting("descending") == "1";
        Country.SelectedIndex = Math.Max(0, countries.IndexOf(Setting("country")));
    }

    string SelectedCountry => Country.SelectedIndex >= 0 && Country.SelectedIndex < countries.Count ? countries[Country.SelectedIndex] : "";

    // все постоянные подписи окна; вызывается при запуске и при смене языка
    void ApplyTexts()
    {
        static void Items(ComboBox box, params string[] items)
        {
            var i = Math.Max(0, box.SelectedIndex);
            box.Items.Clear();
            foreach (var item in items) box.Items.Add(item);
            box.SelectedIndex = i;
        }
        Mode.Header = T("Mode");
        Items(Mode, T("Mode.Plain"), "DoH", T("Mode.IPv6"));
        Purpose.Header = T("Purpose");
        Items(Purpose, T("Purpose.Any"), T("Purpose.Gaming"), T("Purpose.Privacy"), T("Purpose.AdBlock"), T("Purpose.Family"), T("Purpose.Security"), T("Purpose.Favorite"));
        Order.Header = T("Sort");
        Items(Order, T("Sort.Score"), T("Sort.Name"), T("Sort.Address"), T("Sort.Ping"), T("Sort.Speed"), T("Sort.Jitter"), T("Sort.Loss"), T("Sort.Favorite"));
        Country.Header = T("Country");
        Search.Header = T("Search");
        Search.PlaceholderText = T("Search.Hint");
        Start.Content = T("Check");
        ProviderButton.Content = T("MyProvider");
        ToolTipService.SetToolTip(ProviderButton, T("MyProvider.Tip"));
        More.Content = T("More");
        MenuFull.Text = T("Menu.Full");
        MenuOptions.Text = T("Menu.Options");
        MenuCensor.Text = T("Menu.Censor");
        MenuUpdate.Text = T("Menu.Update");
        MenuTune.Text = T("Menu.Tune");
        MenuSystem.Text = T("Menu.System");
        CensorHeader.Text = T("Column.Censor");
        InfoHeader.Text = T("Column.Info");
        MenuAdd.Text = T("Menu.Add");
        MenuExport.Text = T("Menu.Export");
        MenuFlush.Text = T("Menu.Flush");
        MenuRestore.Text = T("Menu.Restore");
        MenuReset.Text = T("Menu.Reset");
        MenuGitHub.Text = T("Menu.GitHub");
        LabelPing.Text = T("Tile.Ping");
        LabelJitter.Text = T("Tile.Jitter");
        LabelLoss.Text = T("Tile.Loss");
        LabelSpeed.Text = T("Tile.Speed");
        ApplyBest.Content = T("Apply");
        foreach (var b in Header.Children.OfType<Button>())
        {
            var tag = (string)b.Tag;
            b.Content = T("Column." + char.ToUpperInvariant(tag[0]) + tag[1..]);
        }
        Empty.Text = T("Empty");

        BuildLanguageMenu();
    }

    void BuildLanguageMenu()
    {
        LanguageMenu.Text = T("Menu.Language");
        LanguageMenu.Items.Clear();
        foreach (var (code, name) in Loc.Languages.Prepend(("", T("Menu.Language.System"))))
        {
            var item = new RadioMenuFlyoutItem { Text = name, GroupName = "language", IsChecked = Setting("lang") == code };
            // меню перестраивается после щелчка, а не во время него
            item.Click += (_, _) => DispatcherQueue.TryEnqueue(() => SetLanguage(code));
            LanguageMenu.Items.Add(item);
        }
    }

    void SetLanguage(string code)
    {
        // идущая проверка и открытые окна пишут свои тексты: сначала дожидаемся их
        if (cts != null || censorCts != null || busy || dialogOpen)
        {
            Status.Text = T("Status.WaitCheck");
            BuildLanguageMenu();
            return;
        }
        var country = SelectedCountry;
        settings["lang"] = code;
        Save(() => Storage.WriteSettings(settings));
        ready = false;
        foreach (var w in censorWindows.Values.ToList()) w.Close();
        foreach (var w in infoWindows.Values.ToList()) w.Close();
        tuneWindow?.Close();
        systemWindow?.Close();
        Loc.Use(code);
        ApplyTexts();
        FillCountries(country);
        Status.Text = "";
        ready = true;
        Render();
    }

    void SaveSettings()
    {
        settings["mode"] = $"{Mode.SelectedIndex}";
        settings["purpose"] = $"{Purpose.SelectedIndex}";
        settings["sort"] = $"{Array.IndexOf(SortKeys, sortKey)}";
        settings["descending"] = descending ? "1" : "0";
        settings["country"] = SelectedCountry;
        if (List.SelectedItem is Server s) settings["selected"] = s.Key;
        Save(() => Storage.WriteSettings(settings));
    }

    // выбранный в прошлый раз; используемый сейчас и так закреплён над списком
    void SelectRemembered()
    {
        if (List.ItemsSource is not List<Server> items) return;
        var s = items.FirstOrDefault(x => x.Key == Setting("selected"));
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
        var narrow = e.NewSize.Width < 1010;
        if (narrow == compact) return;
        compact = narrow;
        List.ItemTemplate = Pinned.ContentTemplate = (DataTemplate)Root.Resources[compact ? "CompactRow" : "WideRow"];
        Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    static List<Server> LoadServers()
    {
        // берём тот каталог, что свежее: из архива программы или обновлённый из меню
        var bundled = Path.Combine(AppContext.BaseDirectory, "data", "catalog.csv");
        var updated = Storage.CatalogFile;
        var catalog = File.Exists(updated) && (!File.Exists(bundled) || File.GetLastWriteTimeUtc(updated) > File.GetLastWriteTimeUtc(bundled))
            ? updated : bundled;
        return Load("providers.csv", true).Concat(Load(catalog, false)).Concat(Storage.ReadCustom().Select(FromEntry)).ToList();
    }

    TuneWindow? tuneWindow;
    SystemWindow? systemWindow;

    void System_Click(object sender, RoutedEventArgs e)
    {
        if (systemWindow == null)
        {
            systemWindow = new SystemWindow();
            systemWindow.Closed += (_, _) => systemWindow = null;
        }
        systemWindow.Activate();
    }

    void Tune_Click(object sender, RoutedEventArgs e)
    {
        if (tuneWindow == null)
        {
            tuneWindow = new TuneWindow(() => cts != null || censorCts != null || busy);
            tuneWindow.Closed += (_, _) => tuneWindow = null;
        }
        tuneWindow.Activate();
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null || censorCts != null || busy) { Status.Text = T("Status.WaitCheck"); return; }
        MenuUpdate.IsEnabled = false;
        Status.Text = T("Status.Updating");
        try
        {
            var rows = await Catalog.Download(CancellationToken.None);
            // обрезанный или чужой ответ не должен заменить рабочий список
            if (rows.Count < 100) { Status.Text = T("Status.UpdateFailed", Catalog.Source); return; }
            if (cts != null || censorCts != null) { Status.Text = T("Status.WaitCheck"); return; }
            Storage.WriteCatalog(rows);
            Reload();
            Status.Text = T("Status.Updated", servers.Count);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            Status.Text = T("Status.UpdateFailed", ex.Message);
        }
        finally { MenuUpdate.IsEnabled = true; }
    }

    // перечитывает списки, не теряя результаты и отметки
    void Reload()
    {
        SaveResults();
        foreach (var w in censorWindows.Values.ToList()) w.Close();
        foreach (var w in infoWindows.Values.ToList()) w.Close();
        servers.Clear();
        servers.AddRange(LoadServers());
        foreach (var s in servers) s.Favorite = favorites.Contains(s.Key);
        AddNetworkServers();
        LoadResults();
        var censorship = Storage.ReadCensorship();
        foreach (var s in servers) s.Censorship = censorship.GetValueOrDefault(s.Key);
        FillCountries();
        Render();
        SelectRemembered();
    }

    // точная проверка замолчала: показываем, что именно не проходит
    async Task Explain(int silent)
    {
        var v6 = Selected == Protocol.V6;
        var lines = new List<string>();
        foreach (var ip in v6 ? new[] { "2606:4700:4700::1111", "2001:4860:4860::8888" } : ["1.1.1.1", "8.8.8.8"])
        {
            var core = await Task.Run(() => ld_dns(ip, "example.com"));
            lines.Add(T("Diag.Line", ip, core >= 0 ? T("Value.Ms", core) : T("Value.No"), await Diagnose.Udp(ip)));
        }
        var text = (silent > 0 ? T("Diag.Silent", silent) : T("Diag.Nothing")) + "\n\n" + string.Join("\n", lines) + "\n\n" + T("Diag.Hint");
        if ((v6 ? routerNote6 : routerNote4) is var dns && (dns.StartsWith("127.") || dns == "::1"))
            text += "\n\n" + T("Diag.Proxy", dns);
        await Show(new ContentDialog
        {
            Title = T("Diag.Title"), CloseButtonText = T("Close"),
            Content = new ScrollViewer { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } }
        });
    }

    static IEnumerable<Server> Load(string file, bool trusted)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", file);
        if (!File.Exists(path)) yield break;
        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split(',');
            if (p.Length < 4 || line.StartsWith('#') || line.StartsWith("name,")) continue;
            string Field(int i) => p.Length > i ? p[i] : "";
            var ip = trusted || IsPublic(p[2]) ? p[2] : "";
            var ip6 = Storage.Canonical6(Field(6));
            if (!trusted && !IsPublic6(ip6)) ip6 = "";
            if (!trusted && ip == "" && ip6 == "") continue;
            yield return new Server(p[0].Length > 60 ? p[0][..60] : p[0], p[1], ip,
                trusted ? Field(5) : "", trusted ? p[3] : "", trusted ? Field(4) : "", trusted,
                ip6, trusted ? Storage.Canonical6(Field(7)) : "");
        }
    }

    static Server FromEntry(Storage.Entry e) => new(e.Name, "", e.Ip, e.Ip2, e.Doh, "custom", false,
        Storage.Canonical6(e.Ip6), Storage.Canonical6(e.Ip62));

    // только обычные публичные адреса 2000::/3, кроме диапазона для примеров
    static bool IsPublic6(string text)
    {
        if (!IPAddress.TryParse(text, out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6) return false;
        var b = ip.GetAddressBytes();
        return (b[0] & 0xE0) == 0x20 && !(b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8);
    }

    // есть ли у компьютера выход по IPv6
    static bool HasIPv6() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Any(n => n.GetIPProperties().UnicastAddresses.Any(a => IsPublic6(a.Address.ToString())));

    static List<string> SystemDns(AddressFamily family) => Adapters().SelectMany(n => n.GetIPProperties().DnsAddresses)
        // fec0:: Windows подставляет сама, когда DNS по IPv6 не задан
        .Where(a => a.AddressFamily == family && !a.IsIPv6SiteLocal)
        .Select(a => a.ToString()).Distinct().ToList();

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
    string Owner => providerName == "" ? T("Server.Provider") : providerName;

    // отмечаем то, чем пользуетесь сейчас; адреса роутера в список не попадают
    void AddNetworkServers()
    {
        var old = servers.Where(s => s.IsVirtual).ToDictionary(s => s.Key);
        servers.RemoveAll(s => s.IsVirtual);
        foreach (var s in servers) s.InUse4 = s.InUse6 = false;
        var current = SystemDns(AddressFamily.InterNetwork);
        var dhcp = DhcpDns().Where(a => !Provider.IsPrivate(a)).Select(a => a.ToString()).ToList();
        routerNote4 = routerNote6 = "";
        if (current.Count > 0 && Provider.IsPrivate(IPAddress.Parse(current[0])))
            routerNote4 = current[0];
        else if (current.Count > 0)
        {
            // известный сервер отмечаем на месте, чтобы не было двух одинаковых строк
            var known = servers.Where(s => s.Ip == current[0])
                .OrderByDescending(s => s.Key == Setting("applied")).ThenByDescending(s => s.Trusted).FirstOrDefault();
            if (known != null) known.InUse4 = true;
            else
            {
                Func<string> title = dhcp.Contains(current[0]) ? () => T("Server.CurrentFrom", Owner) : () => T("Server.Current");
                servers.Insert(0, new Server("current", "", current[0], current.ElementAtOrDefault(1) ?? "", "", "current", true) { Title = title });
            }
        }
        // DNS провайдера добавляем, только если его ещё нет в списке
        if (dhcp.Count > 0 && !current.Contains(dhcp[0]) && servers.All(s => s.Ip != dhcp[0]))
            servers.Insert(0, new Server("isp", "", dhcp[0], dhcp.ElementAtOrDefault(1) ?? "", "", "isp", true) { Title = () => T("Server.Isp", Owner) });
        var current6 = SystemDns(AddressFamily.InterNetworkV6);
        if (current6.Count > 0 && Provider.IsPrivate(IPAddress.Parse(current6[0])))
            routerNote6 = current6[0];
        else if (current6.Count > 0)
        {
            var known = servers.Where(s => s.Ip6 == current6[0])
                .OrderByDescending(s => s.Key == Setting("applied")).ThenByDescending(s => s.Trusted).FirstOrDefault();
            if (known != null) known.InUse6 = true;
            else servers.Insert(0, new Server("current", "", "", "", "", "current", true,
                current6[0], current6.ElementAtOrDefault(1) ?? "") { Title = () => T("Server.Current") });
        }
        foreach (var s in servers.Where(s => s.IsVirtual))
            if (old.TryGetValue(s.Key, out var previous)) s.Keep(previous);
    }

    async void Provider_Click(object sender, RoutedEventArgs e)
    {
        ProviderButton.IsEnabled = false;
        Status.Text = T("Status.Detecting");
        try
        {
            var dhcp = DhcpDns();
            var report = await Provider.Detect(dhcp.FirstOrDefault());
            Status.Text = report.You is { } you ? T("Status.Provider", you.Name) : T("Status.ProviderUnknown");
            if (report.You != null)
            {
                providerName = report.You.Name;
                // во время проверки список не перестраиваем
                if (cts == null) { AddNetworkServers(); Render(); }
            }
            await Show(new ContentDialog
            {
                Title = T("MyProvider"), CloseButtonText = T("Close"),
                Content = new ScrollViewer { Content = new TextBlock { Text = Provider.Describe(report, dhcp), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } }
            });
        }
        catch (Exception ex) { Status.Text = T("Status.ProviderFailed", ex.Message); }
        finally { ProviderButton.IsEnabled = true; }
    }

    void FillCountries(string? keep = null)
    {
        var selected = keep ?? SelectedCountry;
        var byName = StringComparer.Create(System.Globalization.CultureInfo.CurrentUICulture, true);
        var list = servers.Where(s => !s.IsVirtual).DistinctBy(s => s.CountryKey)
            .Select(s => (Key: s.CountryKey, Name: s.CountryName)).OrderBy(c => c.Name, byName).ToList();
        countries = list.Select(c => c.Key).Prepend("").ToList();
        Country.ItemsSource = list.Select(c => c.Name).Prepend(T("Country.All")).ToList();
        Country.SelectedIndex = Math.Max(0, countries.IndexOf(selected));
    }

    Protocol Selected => (Protocol)Math.Max(0, Mode.SelectedIndex);

    bool GamingMode => Tags[Purpose.SelectedIndex] == "gaming";

    List<Server> Filtered()
    {
        var protocol = Selected;
        var country = SelectedCountry;
        var q = Search.Text.Trim();
        var tag = Tags[Purpose.SelectedIndex];
        return servers.Where(s => s.AddressFor(protocol) != ""
            && (s.IsPinned || ((tag == "favorite" ? s.Favorite : tag == "gaming" || s.Has(tag)) && (country == "" || s.CountryKey == country)))
            && (s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || s.AddressFor(protocol).Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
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
        if (sortKey == "favorite")
        {
            // избранные наверху (повторный щелчок переворачивает), внутри групп по оценке
            var first = descending ? view.OrderBy(s => s.Favorite) : view.OrderByDescending(s => s.Favorite);
            return first.ThenBy(s => s.Score == null).ThenBy(s => s.Score).ToList();
        }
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
        // пока меняются подписи, список на миг пуст
        if (!ready || Order.SelectedIndex < 0) return;
        var key = SortKeys[Order.SelectedIndex];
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
        var protocol = Selected;
        foreach (var s in servers) s.View(protocol, GamingMode);
        var view = Filtered();
        // прежние результаты не стираются: каждый режим показывает свои
        foreach (var s in view) s.Refresh();
        var pinned = servers.FirstOrDefault(s => (s.InUse || s.IsCurrent) && s.AddressFor(protocol) != "");
        pinned?.Refresh();
        Pinned.Content = pinned;
        // шаблон строки без сервера рисует пустую кнопку, поэтому прячем его целиком
        Pinned.Visibility = pinned == null ? Visibility.Collapsed : Visibility.Visible;
        var routerNote = protocol == Protocol.V6 ? routerNote6 : routerNote4;
        PinnedTitle.Text = pinned != null ? T("Pinned.Title")
            : routerNote != "" ? T("Summary.Router", routerNote) : T("Pinned.None");
        var selected = List.SelectedItem;
        var sorted = Sort(view.Where(s => s != pinned).ToList());
        List.ItemsSource = sorted;
        if (selected is Server keep && sorted.Contains(keep)) List.SelectedItem = keep;
        shown = pinned == null ? sorted : [pinned, .. sorted];
        Empty.Visibility = sorted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary(shown);
    }

    void Summary(List<Server> view)
    {
        var good = view.Where(s => s.Works).OrderBy(s => s.Score).ToList();
        var best = good.FirstOrDefault();
        Best.Text = best != null ? T("Summary.Best", best.Name, best.Rating)
            : GamingMode ? T("Summary.StartGaming") : T("Summary.Start");
        TilePing.Text = best?.PingText ?? "—";
        TileJitter.Text = best?.JitterText ?? "—";
        TileLoss.Text = best?.LossText ?? "—";
        TileSpeed.Text = best?.SpeedText ?? "—";
        ApplyBest.IsEnabled = best != null;
        var text = T("Summary.Counts", view.Count, good.Count);
        var mine = good.FirstOrDefault(s => s.IsCurrent || s.InUse);
        if (mine != null && best != null && best != mine && mine.Speed > best.Speed)
            text += " " + T("Summary.Faster", mine.Speed - best.Speed);
        if (good.Any(s => s.DnsJitter)) text += " " + T("Summary.NoPing");
        // если теряет большинство серверов, виновата скорее сеть, а не выбор DNS
        var tested = good.Where(s => !s.Quick).ToList();
        if (tested.Count >= 5 && tested.Count(s => s.Loss > 0) * 2 > tested.Count) text += " " + T("Summary.NetworkLoss");
        else if (best is { Quick: false, Loss: > 7 }) text += " " + T("Summary.LossyBest");
        if (GamingMode) text += " " + T("Summary.Gaming");
        var router = Selected == Protocol.V6 ? routerNote6 : routerNote4;
        if (router != "") text += " " + T("Summary.Router", router);
        Stats.Text = text;
    }

    async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { cts.Cancel(); return; }
        await Check(shown.ToList());
    }

    // full = точные замеры для всех отвечающих серверов, а не только для лучших
    async Task Check(List<Server> items, bool full = false)
    {
        if (cts != null || items.Count == 0) return;
        if (Selected == Protocol.V6 && !HasIPv6()) { Status.Text = T("Status.NoIPv6"); return; }
        using var source = cts = new CancellationTokenSource();
        var token = source.Token;
        var gaming = GamingMode;
        var o = CheckOptions.Read(settings);
        var domains = gaming ? GameDomains : CommonDomains;
        Start.Content = T("Stop");
        Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = false;
        Progress.Opacity = 1;
        foreach (var s in items) { s.Clear(); s.Refresh(); }
        // ответы при отсеве: точная проверка не должна превращать их в «не отвечает»
        var first = new Dictionary<Server, Probe.DnsStats>();
        var silent = 0;
        var tested = items.Count;
        try
        {
            // этап 1: быстрый отсев всего списка; этап 2: точная проверка лидеров понемногу,
            // чтобы замеры не мешали друг другу
            if (full || items.Count > o.Finalists)
            {
                await Measure(items, 16, "Status.Progress", gaming, token, s =>
                    (null, Probe.Dns(d => Ask(s, d), CommonDomains, 1, token), true));
                await Drained();
                first = items.Where(s => s.Works).ToDictionary(s => s, s => s.Answer!);
                // пауза, чтобы роутер освободился после тысяч запросов
                await Task.Delay(3000, token);
                // свои, избранные, проверенные и текущий перепроверяются всегда
                items = items.Where(s => s.Works).OrderBy(s => s.Answer!.Loss).ThenBy(s => s.Answer!.Avg).Take(full ? int.MaxValue : o.Finalists)
                    .Union(items.Where(s => s.Trusted || s.Favorite || s.IsCustom || s.IsPinned)).ToList();
            }
            await Measure(items, o.Parallel, "Status.Refining", gaming, token, s =>
            {
                var ping = s.HostIp == "" ? null : Probe.Ping(() => ld_ping(s.HostIp), gaming ? o.GamingPings : o.Pings, gaming ? 100 : 50, token);
                var answer = Probe.Dns(d => Ask(s, d), domains, o.Rounds, token, true, 40);
                if (answer.Avg < 0 && first.TryGetValue(s, out var quick))
                {
                    token.WaitHandle.WaitOne(1500);
                    answer = Probe.Dns(d => Ask(s, d), domains, o.Rounds, token, false, 100);
                    if (answer.Avg < 0)
                    {
                        Interlocked.Increment(ref silent);
                        return (ping, quick, true);
                    }
                }
                if (answer.Avg >= 0) s.Modern = Standards.Check(s.Protocol == Protocol.Doh ? s.Doh : "", s.HostIp, token).GetAwaiter().GetResult();
                return (ping, answer, false);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is DllNotFoundException or AggregateException) { Status.Text = T("Status.CheckFailed", ex.Message); }
        // ждём, пока очередь интерфейса примет последние результаты
        DispatcherQueue.TryEnqueue(async () =>
        {
            var problem = !token.IsCancellationRequested && (silent >= 3 || (tested >= 5 && !items.Any(s => s.Works)));
            Status.Text = token.IsCancellationRequested ? T("Status.Stopped") : T("Status.Done", DateTime.Now);
            cts = null;
            checkedAt = DateTime.Now;
            SaveResults();
            Start.Content = T("Check");
            Mode.IsEnabled = Country.IsEnabled = Search.IsEnabled = Purpose.IsEnabled = true;
            Progress.Opacity = 0;
            Render();
            if (problem) await Explain(silent);
        });
    }

    async void Full_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { Status.Text = T("Status.WaitCheck"); return; }
        var protocol = Selected;
        var count = servers.Count(s => s.AddressFor(protocol) != "");
        var dialog = new ContentDialog
        {
            Title = T("Menu.Full"),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Full.Text", count) },
            PrimaryButtonText = T("Check"), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Primary
        };
        if (await Show(dialog) != ContentDialogResult.Primary || cts != null) return;
        // фильтры сбрасываются, чтобы в списке были все серверы; игровой способ замера остаётся
        Search.Text = "";
        Country.SelectedIndex = 0;
        if (!GamingMode) Purpose.SelectedIndex = 0;
        Render();
        await Check(shown.ToList(), true);
    }

    async void Options_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { Status.Text = T("Status.WaitCheck"); return; }
        var panel = new StackPanel { Spacing = 8 };
        var values = CheckOptions.Read(settings).Values;
        var boxes = CheckOptions.Fields.Select((f, i) => new NumberBox
        {
            Header = T(f.Label), Minimum = f.Min, Maximum = f.Max, Value = values[i],
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline
        }).ToList();
        foreach (var box in boxes) panel.Children.Add(box);
        panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Options.Hint") });
        var dialog = new ContentDialog
        {
            Title = T("Menu.Options"), Content = new ScrollViewer { Content = panel },
            PrimaryButtonText = T("Options.Save"), SecondaryButtonText = T("Options.Defaults"), CloseButtonText = T("Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };
        dialog.SecondaryButtonClick += (_, args) =>
        {
            var defaults = CheckOptions.Default.Values;
            for (var i = 0; i < boxes.Count; i++) boxes[i].Value = defaults[i];
            args.Cancel = true;
        };
        if (await Show(dialog) != ContentDialogResult.Primary) return;
        for (var i = 0; i < boxes.Count; i++)
        {
            var (key, _, min, max) = CheckOptions.Fields[i];
            // пустое поле даёт NaN: тогда остаётся прежнее значение
            if (double.IsFinite(boxes[i].Value)) settings[key] = $"{(int)Math.Clamp(boxes[i].Value, min, max)}";
        }
        Save(() => Storage.WriteSettings(settings));
    }

    readonly Dictionary<string, CensorWindow> censorWindows = [];
    CancellationTokenSource? censorCts;

    readonly Dictionary<string, InfoWindow> infoWindows = [];

    void Info_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is Server s) OpenInfo(s);
    }

    void OpenInfo(Server s)
    {
        if (!infoWindows.TryGetValue(s.Key, out var window))
        {
            infoWindows[s.Key] = window = new InfoWindow(s, Copy, () => OpenCensor(s));
            window.Closed += (_, _) => infoWindows.Remove(s.Key);
        }
        window.Activate();
    }

    void Censor_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is Server s) OpenCensor(s);
    }

    void OpenCensor(Server s)
    {
        if (!censorWindows.TryGetValue(s.Key, out var window))
        {
            censorWindows[s.Key] = window = new CensorWindow(s, CheckCensorship);
            window.Closed += (_, _) => censorWindows.Remove(s.Key);
        }
        window.Activate();
    }

    async Task CheckCensorship(Server s, Action<int> progress, CancellationToken token)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "checksites.csv");
        var sites = Censor.ReadSites(File.ReadLines(path));
        var ip = Selected == Protocol.V6 && s.Ip6 != "" ? s.Ip6 : s.Ip != "" ? s.Ip : s.Ip6;
        var doh = s.Doh != "" && (Selected == Protocol.Doh || ip == "") ? s.Doh : "";
        s.Censorship = await Task.Run(() => Censor.Check(doh, ip, sites, progress, token), token);
        s.Refresh();
        SaveCensorship();
    }

    void SaveCensorship()
    {
        var all = Storage.ReadCensorship();
        foreach (var s in servers) if (s.Censorship != null) all[s.Key] = s.Censorship;
        Save(() => Storage.WriteCensorship(all));
    }

    async void CensorAll_Click(object sender, RoutedEventArgs e)
    {
        // повторный выбор пункта останавливает проверку
        if (censorCts != null) { censorCts.Cancel(); return; }
        if (cts != null) { Status.Text = T("Status.WaitCheck"); return; }
        if (shown.Count == 0) return;
        var items = shown.Take(CensorBatch).ToList();
        var dialog = new ContentDialog
        {
            Title = T("Menu.Censor"),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Censor.BatchText", items.Count) + "\n\n" + T("Censor.Notice") },
            PrimaryButtonText = T("Check"), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Close
        };
        if (await Show(dialog) != ContentDialogResult.Primary || censorCts != null) return;
        using var source = censorCts = new CancellationTokenSource();
        var count = 0;
        try
        {
            // по одному серверу: внутри уже идёт несколько соединений сразу
            foreach (var s in items)
            {
                Status.Text = T("Censor.BatchProgress", ++count, items.Count);
                await CheckCensorship(s, _ => { }, source.Token);
            }
            Status.Text = T("Censor.BatchDone", count);
        }
        catch (OperationCanceledException) { Status.Text = T("Status.Stopped"); }
        catch (Exception ex) { Status.Text = T("Run.Error", ex.Message); }
        finally { censorCts = null; }
    }

    static double Ask(Server s, string domain) => s.Protocol == Protocol.Doh ? ld_doh(s.Doh, domain) : ld_dns(s.HostIp, domain);

    // ждём, пока интерфейс запишет все результаты из очереди
    Task Drained()
    {
        var done = new TaskCompletionSource();
        DispatcherQueue.TryEnqueue(() => done.SetResult());
        return done.Task;
    }

    async Task Measure(List<Server> items, int parallel, string status, bool gaming, CancellationToken token,
        Func<Server, (Probe.PingStats?, Probe.DnsStats, bool)> measure)
    {
        var count = 0;
        var time = Stopwatch.StartNew();
        Progress.Maximum = items.Count;
        Progress.Value = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = token };
        await Parallel.ForEachAsync(items, options, async (s, ct) =>
        {
            var (ping, answer, quick) = await Task.Factory.StartNew(() => measure(s), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested) return;
                s.Results[(s.Protocol, gaming)] = new(ping, answer, quick);
                s.Refresh();
                Progress.Value = ++count;
                var minutes = Math.Ceiling(time.Elapsed.TotalMinutes / count * (items.Count - count));
                Status.Text = T(status, count, items.Count) + (count >= 10 && minutes > 1 ? " " + T("Status.Left", minutes) : "");
                // долгая проверка не должна пропасть, если программу закроют на середине
                if (count % 100 == 0) { checkedAt = DateTime.Now; SaveResults(); }
            });
        });
    }

    Server? BestShown() => shown.Where(x => x.Works).MinBy(x => x.Score);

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
        ShowMenu(s, List, e);
    }

    void Pinned_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (Pinned.Content is Server s) ShowMenu(s, Pinned, e);
    }

    void ShowMenu(Server s, UIElement anchor, ContextRequestedEventArgs e)
    {
        var menu = new MenuFlyout();
        void Item(string text, Action action, bool enabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Item(T("Apply"), () => Apply_Click(List, new()), s.Addresses.Count > 0 && !s.IsCurrent && !s.InUse);
        Item(T("Context.CheckOne"), async () => await Check([s]), cts == null);
        Item(T("Context.Details"), () => OpenInfo(s));
        Item(T("Censor.Title"), () => OpenCensor(s));
        menu.Items.Add(new MenuFlyoutSeparator());
        var copied = s.Protocol == Protocol.V6 ? new[] { s.Ip6, s.Ip62 } : new[] { s.Ip, s.Ip2 };
        Item(T("Context.CopyIp"), () => Copy(string.Join(", ", copied.Where(a => a != ""))), copied[0] != "");
        Item(T("Context.CopyDoh"), () => Copy(s.Doh), s.Doh != "");
        Item(s.StarTip, () => Toggle(s), !s.IsVirtual);
        if (s.IsCustom) Item(T("Context.Remove"), () => Remove(s), cts == null);
        if (e.TryGetPosition(anchor, out var point)) menu.ShowAt(anchor, new FlyoutShowOptions { Position = point });
        else menu.ShowAt((FrameworkElement)e.OriginalSource);
        e.Handled = true;
    }

    void Copy(string text)
    {
        var data = new DataPackage();
        data.SetText(text);
        Clipboard.SetContent(data);
        Status.Text = T("Status.Copied", text);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = T("Status.SaveFailed", ex.Message); }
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

    async void Add_Click(object sender, RoutedEventArgs e)
    {
        if (cts != null) { Status.Text = T("Status.WaitCheck"); return; }
        TextBox Box(string header, string hint) => new() { Header = header, PlaceholderText = hint };
        var name = Box(T("Add.Name"), T("Add.NameHint"));
        var ip = Box(T("Add.Ip"), "9.9.9.9");
        var ip2 = Box(T("Add.Ip2"), "149.112.112.112");
        var ip6 = Box(T("Add.Ip6"), "2620:fe::fe");
        var ip62 = Box(T("Add.Ip62"), "2620:fe::9");
        var doh = Box(T("Add.Doh"), "https://dns.example.com/dns-query");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 8 };
        foreach (var c in new UIElement[] { name, ip, ip2, ip6, ip62, doh, error }) panel.Children.Add(c);
        var dialog = new ContentDialog
        {
            Title = T("Add.Title"), Content = new ScrollViewer { Content = panel },
            PrimaryButtonText = T("Add.Button"), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Primary
        };
        Storage.Entry Read() => new(name.Text.Trim(), ip.Text.Trim(), ip2.Text.Trim(), doh.Text.Trim(), ip6.Text.Trim(), ip62.Text.Trim());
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
        var items = shown;
        if (!items.Any(s => s.Answer != null)) { Status.Text = T("Status.CheckFirst"); return; }
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LoopDNS");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"results-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            // Excel ждёт разделитель из региональных настроек Windows
            var separator = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ListSeparator;
            var rows = items.Where(s => s.Answer != null)
                .Select(s => string.Join(separator, new[] { s.Name, s.CountryName, s.Address, s.PingText, s.SpeedText, s.JitterText, s.LossText, s.Rating }.Select(Probe.Csv)))
                .Prepend(T("Csv.Header").Replace(";", separator));
            // с BOM, чтобы Excel правильно прочитал буквы любого языка
            File.WriteAllLines(path, rows, new UTF8Encoding(true));
            Status.Text = T("Status.Saved", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = T("Status.SaveFailed", ex.Message); }
    }

    async void Apply_Click(object sender, RoutedEventArgs e)
    {
        // кнопка в карточке относится к лучшему серверу, остальное к выбранной строке
        var s = ReferenceEquals(sender, ApplyBest) ? BestShown() : List.SelectedItem as Server ?? BestShown();
        if (s == null || s.Addresses.Count == 0) { Status.Text = T("Status.PickServer"); return; }
        if (s.IsCurrent) { Status.Text = T("Status.AlreadyUsed"); return; }
        // записываются и IPv4, и IPv6: иначе часть запросов пойдёт на прежний DNS
        var ips = s.Addresses.Select(IPAddress.Parse).ToList();
        // на адаптере с выключенным IPv6 запись таких адресов закончилась бы ошибкой
        if (!Adapters().All(n => n.Supports(NetworkInterfaceComponent.IPv6)))
            ips.RemoveAll(a => a.AddressFamily == AddressFamily.InterNetworkV6);
        if (ips.Count == 0) { Status.Text = T("Status.NoIPv6"); return; }
        var warning = s.Trusted ? T("Confirm.Trusted") : T("Confirm.Untrusted");
        if (s.Ip6 == "" && HasIPv6()) warning += "\n\n" + T("Confirm.NoIPv6");
        if (s.Ip == "") warning += "\n\n" + T("Confirm.NoIPv4");
        var dialog = new ContentDialog
        {
            Title = T("Confirm.Title", s.Name, string.Join(", ", ips)),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = warning },
            PrimaryButtonText = T("Confirm.Apply"), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Close
        };
        if (await Show(dialog) != ContentDialogResult.Primary) return;
        // запоминаем выбор сразу: при одинаковых адресах отметится именно этот сервер
        settings["applied"] = settings["selected"] = s.Key;
        Save(() => Storage.WriteSettings(settings));
        await Run(T("Run.Apply"), log => Network.Apply(ips, log));
    }

    async void Restore_Click(object sender, RoutedEventArgs e) => await Run(T("Run.Restore"), Network.Restore);
    async void Reset_Click(object sender, RoutedEventArgs e) => await Run(T("Run.Auto"), Network.Auto);
    async void Flush_Click(object sender, RoutedEventArgs e) => await Run(T("Run.Flush"), Network.Flush);

    // через explorer, чтобы браузер не открылся с правами администратора
    void GitHub_Click(object sender, RoutedEventArgs e)
    {
        if (!OpenLink(Profile)) Copy(Profile);
    }

    internal static bool OpenLink(string url)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(explorer, url)?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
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
        catch (Exception ex) { Log(T("Run.Error", ex.Message)); }
        finally
        {
            busy = false;
            ring.IsActive = false;
            ring.Visibility = Visibility.Collapsed;
            dialog.CloseButtonText = T("Close");
        }
        await shown;
        if (cts == null) { AddNetworkServers(); Render(); SelectRemembered(); }
    }
}
