// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Окно с подробностями проверки блокировок одного сервера.
sealed class CensorWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);

    const string NetFreedom = "https://github.com/PsyGioX/NetFreedom";

    readonly Server server;
    readonly Func<Server, Action<int>, CancellationToken, Task> check;
    readonly StackPanel rows = new() { Spacing = 10 };
    readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap };
    readonly Button start = new();
    CancellationTokenSource? cts;

    public CensorWindow(Server server, Func<Server, Action<int>, CancellationToken, Task> check)
    {
        this.server = server;
        this.check = check;
        Title = $"{T("Censor.Title")}: {server.Name}";
        SystemBackdrop = new MicaBackdrop();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new((int)(620 * scale), (int)(720 * scale)));

        var panel = new StackPanel { Spacing = 12, Padding = new Thickness(20) };
        panel.Children.Add(summary);
        panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Censor.Notice"), Opacity = 0.7 });
        panel.Children.Add(start);
        panel.Children.Add(rows);

        // что делать дальше: смена DNS помогает только от блокировки на уровне DNS
        var about = new StackPanel { Spacing = 6, Padding = new Thickness(0, 12, 0, 0) };
        about.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Censor.Help"), IsTextSelectionEnabled = true });
        about.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = T("Censor.NetFreedom"), IsTextSelectionEnabled = true });
        var link = new HyperlinkButton { Content = "github.com/PsyGioX/NetFreedom" };
        ToolTipService.SetToolTip(link, NetFreedom);
        link.Click += (_, _) => { if (!MainWindow.OpenLink(NetFreedom)) link.Content = NetFreedom; };
        about.Children.Add(link);
        panel.Children.Add(about);
        Content = new ScrollViewer { Content = panel };

        start.Click += async (_, _) => await Start();
        Closed += (_, _) => cts?.Cancel();
        Show();
    }

    static string Key(Enum value) => $"Censor.{value.GetType().Name}.{value}";

    async Task Start()
    {
        if (cts != null) { cts.Cancel(); return; }
        using var source = cts = new CancellationTokenSource();
        start.Content = T("Stop");
        rows.Children.Clear();
        try
        {
            await check(server, n => DispatcherQueue.TryEnqueue(() => summary.Text = T("Censor.Progress", n)), source.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { summary.Text = T("Run.Error", e.Message); cts = null; start.Content = T("Check"); return; }
        cts = null;
        if (!source.IsCancellationRequested) Show();
        else { summary.Text = T("Status.Stopped"); start.Content = T("Check"); }
    }

    void Show()
    {
        rows.Children.Clear();
        var report = server.Censorship;
        start.Content = T("Check");
        if (report == null) { summary.Text = T("Censor.Level.Unknown"); return; }
        var lines = new List<string> { T(Key(report.Level)), T("Censor.Checked", report.Time, report.Doh ? "DoH" : "DNS") };
        if (report.Hijack) lines.Add(T("Censor.Hijack"));
        summary.Text = string.Join("\n", lines);
        // сначала то, что заблокировано или вызывает вопросы
        foreach (var s in report.Sites.OrderBy(s => s.Filter).ThenBy(s => s.Dns == Censor.Dns.Ok && s.Link == Censor.Link.Ok))
        {
            var color = s.Filter ? Server.Neutral
                : s.Dns == Censor.Dns.Blocked ? Server.Bad
                : s.Dns == Censor.Dns.Ok && s.Link == Censor.Link.Ok ? Server.Good
                : s.Dns == Censor.Dns.Skipped ? Server.Neutral : Server.Fair;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = color, VerticalAlignment = VerticalAlignment.Center });
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 500, IsTextSelectionEnabled = true };
            var details = $"DNS: {T(Key(s.Dns))}" + (s.Ips == "" ? "" : $" ({s.Ips})");
            if (s.Link != Censor.Link.Unknown) details += "\n" + T("Censor.Connection", T(Key(s.Link)));
            if (s.Filter) details += "\n" + T("Censor.FilterNote");
            text.Text = $"{s.Domain} · {T("Censor.Category." + s.Category)}\n{details}";
            row.Children.Add(text);
            rows.Children.Add(row);
        }
    }
}
