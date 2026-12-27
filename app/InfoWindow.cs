// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Окно со всеми сведениями об одном DNS-сервере.
sealed class InfoWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);

    static readonly (string Tag, string Label)[] Purposes =
        [("gaming", "Purpose.Gaming"), ("privacy", "Purpose.Privacy"), ("adblock", "Purpose.AdBlock"), ("family", "Purpose.Family"), ("security", "Purpose.Security")];

    readonly Server server;
    readonly Action<string> copy;
    readonly StackPanel body = new() { Spacing = 16 };
    readonly TextBlock owner = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    public InfoWindow(Server server, Action<string> copy, Action openCensorship)
    {
        this.server = server;
        this.copy = copy;
        Title = $"{T("Info.Title")}: {server.Name}";
        SystemBackdrop = new MicaBackdrop();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new((int)(560 * scale), (int)(720 * scale)));

        var panel = new StackPanel { Spacing = 16, Padding = new Thickness(20) };
        panel.Children.Add(body);

        // владелец сети узнаётся по кнопке: для этого адрес сервера уходит в RIPEstat
        var host = server.Ip != "" ? server.Ip : server.Ip6;
        if (IPAddress.TryParse(host, out var ip) && !Provider.IsPrivate(ip))
        {
            var ask = new Button { Content = T("Info.Owner") };
            ask.Click += async (_, _) =>
            {
                ask.IsEnabled = false;
                owner.Text = T("Info.OwnerWait");
                var network = await Provider.Owner(host);
                owner.Text = network == null ? T("Info.OwnerFailed") : T("Info.OwnerResult", network.Name, network.Asn);
                ask.IsEnabled = network == null;
            };
            panel.Children.Add(ask);
            panel.Children.Add(owner);
        }
        var censorship = new Button { Content = T("Censor.Title") };
        censorship.Click += (_, _) => openCensorship();
        panel.Children.Add(censorship);
        Content = new ScrollViewer { Content = panel };

        server.PropertyChanged += Changed;
        Closed += (_, _) => server.PropertyChanged -= Changed;
        Show();
    }

    void Changed(object? sender, PropertyChangedEventArgs e) => Show();

    void Section(string title, params string[] lines)
    {
        var section = new StackPanel { Spacing = 4 };
        section.Children.Add(new TextBlock { Text = title, FontSize = 16 });
        section.Children.Add(new TextBlock { Text = string.Join("\n", lines), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        body.Children.Add(section);
    }

    void Address(string label, string value)
    {
        if (value == "") return;
        var row = new StackPanel { Spacing = 2 };
        row.Children.Add(new TextBlock { Text = label, Opacity = 0.7 });
        row.Children.Add(new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        var button = new Button { Content = T("Info.Copy") };
        button.Click += (_, _) => copy(value);
        row.Children.Add(button);
        body.Children.Add(row);
    }

    void Show()
    {
        body.Children.Clear();
        var kind = server.IsVirtual ? "Country.Network" : server.IsCustom ? "Info.Custom" : server.Trusted ? "Info.Trusted" : "Info.Catalog";
        var tags = Purposes.Where(p => server.Has(p.Tag)).Select(p => T(p.Label)).ToList();
        var about = new List<string> { server.CountryName, T(kind) };
        about.Add(T("Info.Purposes", tags.Count == 0 ? T("Info.NoPurposes") : string.Join(", ", tags)));
        if (server.InUse || server.IsCurrent) about.Add(T("Pinned.Title"));
        if (server.Favorite) about.Add(T("Purpose.Favorite"));
        Section(server.Name, about.ToArray());

        Address(T("Add.Ip"), server.Ip);
        Address(T("Add.Ip2"), server.Ip2);
        Address(T("Details.Ip6"), server.Ip6);
        Address(T("Details.Ip62"), server.Ip62);
        Address("DoH", server.Doh);

        var results = new List<string>();
        foreach (var ((protocol, gaming), r) in server.Results.OrderBy(r => r.Key.Protocol).ThenBy(r => r.Key.Gaming))
        {
            var mode = (protocol switch { Protocol.Doh => "DoH", Protocol.V6 => T("Mode.IPv6"), _ => T("Mode.Plain") }) + (gaming ? " " + T("Details.ForGaming") : "");
            if (r.Answer.Avg < 0) { results.Add($"{mode}: {T("Details.NoAnswer")}"); continue; }
            var ping = r.Quick ? "—" : r.Ping == null ? T("Value.No") : T("Value.Ms", r.Ping.Avg);
            var jitter = r.Quick ? "—" : T("Value.Ms", gaming && r.Ping != null ? r.Ping.Jitter : r.Answer.Jitter);
            var line = $"{mode}: " + T("Metrics", ping, T("Value.Ms", r.Answer.Avg), jitter, $"{r.Answer.Loss:0}%");
            if (r.Quick) line += $" ({T("Rating.Quick")})";
            results.Add(line);
        }
        Section(T("Info.Results"), results.Count == 0 ? [T("Details.Unchecked")] : results.ToArray());

        if (server.Modern is { } m)
        {
            string Mark(bool? v) => T(v == null ? "Std.Unknown" : v.Value ? "Std.Yes" : "Std.No");
            Section(T("Std.Title"), $"DNSSEC: {Mark(m.Dnssec)}", $"EDNS0: {Mark(m.Edns)}", $"IPv6 (AAAA): {Mark(m.Ipv6)}",
                $"HTTPS (SVCB): {Mark(m.Https)}", $"TCP/53: {Mark(m.Tcp)}", $"DoT/853: {Mark(m.Dot)}");
        }
        Section(T("Censor.Title"), server.CensorTip);
    }
}
