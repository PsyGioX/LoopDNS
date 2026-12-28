// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Окно «Оптимизация системы»: службы по выбору и режим производительности.
sealed class SystemWindow : Window
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);

    static readonly (string Name, string Url)[] Sources =
    [
        ("Microsoft: system services", "https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services"),
        ("Microsoft: processor power options", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/configure-processor-power-management-options"),
        ("Microsoft: CPMinCores", "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-core-parking-cpmincores"),
        ("Microsoft: powercfg", "https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options")
    ];

    readonly ComboBox goal = new();
    readonly List<(SystemTuner.Item Item, CheckBox Box, TextBlock Info)> rows = [];
    readonly CheckBox performance = new(), cores = new(), battery = new();
    readonly Button apply = new(), restore = new();
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    // что показано сейчас: схему питания трогаем, только если галочки изменились
    (bool, bool, bool) shown;
    bool working;

    public SystemWindow()
    {
        Title = T("Sys.Title");
        SystemBackdrop = new MicaBackdrop();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new((int)(640 * scale), (int)(780 * scale)));

        var panel = new StackPanel { Spacing = 8, Padding = new Thickness(20) };
        void Text(string text, double opacity = 1) =>
            panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity, IsTextSelectionEnabled = true });

        var laptop = SystemTuner.IsLaptop;
        Text(T("Sys.Intro"));
        Text(T(laptop ? "Sys.Laptop" : "Sys.Desktop"), 0.7);

        Text(T("Sys.Power"));
        foreach (var (box, key) in new[] { (performance, "Sys.Performance"), (cores, "Sys.Cores"), (battery, "Sys.Battery") })
        {
            if (box == battery && !laptop) continue;
            box.Content = T(key);
            panel.Children.Add(box);
            Text(T(key + ".Hint"), 0.7);
        }

        Text(T("Sys.Services"));
        goal.Header = T("Tune.Goal");
        goal.ItemsSource = new[] { T("Tune.Goal.Games"), T("Sys.Goal.Work"), T("Sys.Goal.Minimum") };
        goal.SelectionChanged += (_, _) =>
        {
            if (goal.SelectedIndex < 0) return;
            foreach (var r in rows) r.Box.IsChecked = (r.Item.Goals & (1 << goal.SelectedIndex)) != 0;
        };
        panel.Children.Add(goal);
        foreach (var item in SystemTuner.Services)
        {
            var box = new CheckBox { Content = T($"Svc.{item.Key}") };
            var info = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
            rows.Add((item, box, info));
            panel.Children.Add(box);
            panel.Children.Add(info);
        }

        apply.Content = T("Confirm.Apply");
        restore.Content = T("Tune.Restore");
        apply.Click += async (_, _) => await Change(() =>
        {
            var chosen = rows.Where(r => r.Box.IsChecked == true).Select(r => r.Item.Name).ToHashSet();
            var power = Chosen();
            return SystemTuner.Apply(chosen, power == shown ? null : new(power.Item1, power.Item2, power.Item3));
        });
        restore.Click += async (_, _) => await Change(SystemTuner.Restore);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(apply);
        buttons.Children.Add(restore);
        panel.Children.Add(buttons);
        panel.Children.Add(status);

        Text(T("Sys.Not"));
        Text(T("Tune.Sources"), 0.7);
        foreach (var (name, url) in Sources)
        {
            var link = new HyperlinkButton { Content = name };
            ToolTipService.SetToolTip(link, url);
            link.Click += (_, _) => { if (!MainWindow.OpenLink(url)) link.Content = url; };
            panel.Children.Add(link);
        }
        Content = new ScrollViewer { Content = panel };
        apply.IsEnabled = restore.IsEnabled = false;
        _ = Refresh();
    }

    (bool, bool, bool) Chosen() => (performance.IsChecked == true, cores.IsChecked == true, battery.IsChecked == true);

    // показываем то, что уже сделано программой; сами ничего заранее не отмечаем
    async Task Refresh()
    {
        try
        {
            var saved = SystemTuner.Read();
            foreach (var (item, box, info) in rows)
            {
                var now = SystemTuner.Startup(item.Name);
                box.IsEnabled = now != null;
                box.IsChecked = saved.Services.ContainsKey(item.Name);
                var state = now?.Start switch { null => "Sys.State.Missing", 4 => "Sys.State.Disabled", 2 => "Sys.State.Auto", _ => "Sys.State.Manual" };
                info.Text = $"{T($"Svc.{item.Key}.Hint")} ({item.Name}: {T(state)})";
            }
            // если пользователь сменил схему в Windows, галочки снимаются
            var power = await SystemTuner.PlanActive() ? saved.Applied : null;
            performance.IsChecked = power?.MaxPerformance == true;
            cores.IsChecked = power?.AllCores == true;
            battery.IsChecked = power?.Battery == true;
            shown = Chosen();
        }
        catch (Exception e) { status.Text = T("Run.Error", e.Message); }
        apply.IsEnabled = restore.IsEnabled = true;
    }

    async Task Change(Func<Task<string>> action)
    {
        if (working) return;
        working = true;
        apply.IsEnabled = restore.IsEnabled = false;
        status.Text = T("Tune.Working");
        try { status.Text = await action(); }
        catch (Exception e) { status.Text = T("Run.Error", e.Message); }
        goal.SelectedIndex = -1;
        await Refresh();
        working = false;
    }
}
