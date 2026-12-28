// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Окно «Оптимизация трафика»: профили, откат и тест задержки под нагрузкой.
sealed class TuneWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);

    static readonly (string Name, string Url)[] Sources =
    [
        ("Microsoft: network adapter tuning", "https://learn.microsoft.com/en-us/windows-server/networking/technologies/network-subsystem/net-sub-performance-tuning-nics"),
        ("Microsoft: Delivery Optimization", "https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deliveryoptimization"),
        ("Microsoft: TcpAckFrequency", "https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/registry-entry-control-tcp-acknowledgment-behavior"),
        ("IETF RFC 8290: FQ-CoDel", "https://www.rfc-editor.org/info/rfc8290/"),
        ("Karlstad University (SE): CAKE", "https://arxiv.org/abs/1804.07617")
    ];

    readonly Func<bool> busy;
    readonly ComboBox goal = new();
    readonly CheckBox autotuning = new(), lowLatency = new(), background = new();
    readonly Button apply = new(), restore = new(), test = new();
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock state = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    readonly TextBlock latency = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    CancellationTokenSource? cts;
    bool working;

    public TuneWindow(Func<bool> busy)
    {
        this.busy = busy;
        Title = T("Tune.Title");
        SystemBackdrop = new MicaBackdrop();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new((int)(640 * scale), (int)(780 * scale)));

        var panel = new StackPanel { Spacing = 10, Padding = new Thickness(20) };
        void Text(string text, double opacity = 1) =>
            panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity, IsTextSelectionEnabled = true });

        Text(T("Tune.Intro"));
        goal.Header = T("Tune.Goal");
        goal.ItemsSource = new[] { T("Tune.Goal.Games"), T("Tune.Goal.Stream"), T("Tune.Goal.Download") };
        goal.SelectionChanged += (_, _) => Choose();
        panel.Children.Add(goal);
        foreach (var (box, key) in new[] { (autotuning, "Tune.Autotuning"), (lowLatency, "Tune.LowLatency"), (background, "Tune.Background") })
        {
            box.Content = T(key);
            panel.Children.Add(box);
            Text(T(key + ".Hint"), 0.7);
        }
        apply.Content = T("Confirm.Apply");
        restore.Content = T("Tune.Restore");
        apply.Click += async (_, _) => await Change(() => Tuner.Apply(new(autotuning.IsChecked == true, lowLatency.IsChecked == true, background.IsChecked == true)));
        restore.Click += async (_, _) => await Change(Tuner.Restore);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(apply);
        buttons.Children.Add(restore);
        panel.Children.Add(buttons);
        panel.Children.Add(status);
        panel.Children.Add(state);

        Text(T("Tune.Test.Title"));
        Text(T("Tune.Test.Hint"), 0.7);
        test.Content = T("Check");
        test.Click += async (_, _) => await Test();
        panel.Children.Add(test);
        panel.Children.Add(latency);

        Text(T("Tune.Not"));
        Text(T("Tune.Sources"), 0.7);
        foreach (var (name, url) in Sources)
        {
            var link = new HyperlinkButton { Content = name };
            ToolTipService.SetToolTip(link, url);
            link.Click += (_, _) => { if (!MainWindow.OpenLink(url)) link.Content = url; };
            panel.Children.Add(link);
        }
        Content = new ScrollViewer { Content = panel };
        goal.SelectedIndex = 0;
        Choose();
        Closed += (_, _) => cts?.Cancel();
        _ = Refresh();
    }

    void Choose()
    {
        var plan = Tuner.For(goal.SelectedIndex);
        (autotuning.IsChecked, lowLatency.IsChecked, background.IsChecked) = (plan.Autotuning, plan.LowLatency, plan.LimitBackground);
    }

    async Task Refresh()
    {
        try { state.Text = await Tuner.Current(); }
        catch (Exception e) { state.Text = T("Run.Error", e.Message); }
    }

    async Task Change(Func<Task<string>> action)
    {
        // смена настроек адаптера на секунду рвёт связь и испортила бы замеры
        if (working || cts != null || busy()) { status.Text = T("Status.WaitCheck"); return; }
        working = true;
        apply.IsEnabled = restore.IsEnabled = test.IsEnabled = false;
        status.Text = T("Tune.Working");
        try { status.Text = await action(); }
        catch (Exception e) { status.Text = T("Run.Error", e.Message); }
        await Refresh();
        working = false;
        apply.IsEnabled = restore.IsEnabled = test.IsEnabled = true;
    }

    async Task Test()
    {
        if (cts != null) { cts.Cancel(); return; }
        if (working || busy()) { latency.Text = T("Status.WaitCheck"); return; }
        using var source = cts = new CancellationTokenSource();
        test.Content = T("Stop");
        try
        {
            var r = await LoadTest.Run(n => latency.Text = T($"Tune.Test.Stage{n}"), source.Token);
            latency.Text = r == null ? T("Tune.Test.Failed")
                : T("Tune.Test.Result", r.Idle, r.Download, r.DownMbit, r.Upload, r.UpMbit) + "\n\n"
                    + T($"Tune.Test.Verdict{LoadTest.Verdict(r.Idle, r.Download, r.Upload)}");
        }
        catch (OperationCanceledException) { latency.Text = T("Status.Stopped"); }
        catch (Exception e) { latency.Text = T("Run.Error", e.Message); }
        cts = null;
        test.Content = T("Check");
    }
}
