// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Службы и электропитание. Всё, что меняется, сначала запоминается.
static class SystemTuner
{
    /// Только то, что Microsoft разрешает отключать. Защиты, обновлений, сети и звука здесь нет намеренно.
    /// Goals: биты 1 игры, 2 работа, 4 минимум фона — где служба отмечается заранее.
    public record Item(string Name, string Key, int Goals);
    public static readonly Item[] Services =
    [
        new("Fax", "Fax", 7),
        new("RetailDemo", "RetailDemo", 7),
        new("MapsBroker", "Maps", 5),
        new("DiagTrack", "Telemetry", 5),
        new("wisvc", "Insider", 7),
        new("WMPNetworkSvc", "MediaSharing", 7),
        new("XblAuthManager", "XboxAuth", 6),
        new("XblGameSave", "XboxSave", 6),
        new("XboxNetApiSvc", "XboxNet", 6),
        new("XboxGipSvc", "XboxPad", 0),
        new("WSearch", "Search", 0),
        new("Spooler", "Print", 0),
        new("PrintNotify", "PrintNotify", 0),
        new("bthserv", "Bluetooth", 0),
        new("WbioSrvc", "Biometric", 0),
        new("lfsvc", "Location", 0),
        new("SensorService", "Sensors", 0),
        new("SCardSvr", "SmartCard", 0),
        new("PhoneSvc", "Phone", 0),
        new("icssvc", "Hotspot", 0)
    ];

    public record State(int Start, bool Delayed, bool Running);
    public record Saved(Dictionary<string, State> Services, Guid? Plan, Power? Applied = null);
    public record Power(bool MaxPerformance, bool AllCores, bool Battery);

    // наша копия схемы питания: исходную пользовательскую не трогаем
    static readonly Guid Ours = new("7a1c0f5e-4c1d-4f55-9c3b-10d5d0a5c0de");
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoopDNS");
    static readonly string Backup = Path.Combine(Dir, "system.json");

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte AcLine, Battery, Percent, Flag; public int Life, FullLife; }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out PowerStatus status);

    // 128 = батареи нет, 255 = неизвестно
    public static bool IsLaptop => GetSystemPowerStatus(out var s) && s.Battery is not (128 or 255) && (s.Battery & 128) == 0;

    /// файл доступен пользователю: принимаются только службы из списка и обычные значения
    public static Saved Parse(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Saved>(json);
            var known = Services.Select(i => i.Name).ToHashSet();
            return new((s?.Services ?? []).Where(p => known.Contains(p.Key) && p.Value is { Start: >= 2 and <= 4 })
                .ToDictionary(p => p.Key, p => p.Value), s?.Plan == Ours ? null : s?.Plan, s?.Applied);
        }
        catch (JsonException) { return new([], null); }
    }

    public static Saved Read() => File.Exists(Backup) ? Parse(File.ReadAllText(Backup)) : new([], null);

    static void Write(Saved s)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Backup + ".tmp", JsonSerializer.Serialize(s));
        File.Move(Backup + ".tmp", Backup, true);
    }

    /// 2 авто, 3 вручную, 4 отключена; null = службы на этом ПК нет
    public static (int Start, bool Delayed)? Startup(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
        return key?.GetValue("Start") is int start ? (start, key.GetValue("DelayedAutostart") is 1) : null;
    }

    // полный путь: программа с правами администратора не должна искать утилиты по PATH
    static string Tool(string name, string args) =>
        $"& \"$env:SystemRoot\\System32\\{name}\" {args} | Out-Null; if ($LASTEXITCODE) {{ throw '{name}' }}; ";

    /// команда, неудача которой не мешает: в PowerShell 5.1 её нужно ловить, а не прятать вывод ошибок
    static string Optional(string name, string args) =>
        $"try {{ & \"$env:SystemRoot\\System32\\{name}\" {args} 2>&1 | Out-Null }} catch {{ }}; ";

    static async Task<bool> Run(string script) => await Network.Elevated(script) == 0;

    static async Task<bool> Disable(string name) => await Run(
        Tool("sc.exe", $"config {name} start= disabled") +
        // служба, от которой зависят другие, остановится после перезагрузки
        $"Stop-Service -Name {name} -ErrorAction SilentlyContinue; ");

    static async Task<bool> Enable(string name, State was)
    {
        var mode = was.Start switch { 2 => was.Delayed ? "delayed-auto" : "auto", 3 => "demand", _ => "disabled" };
        return await Run(Tool("sc.exe", $"config {name} start= {mode}") +
            (was.Running ? $"Start-Service -Name {name} -ErrorAction SilentlyContinue; " : ""));
    }

    static async Task<Guid?> ActivePlan()
    {
        var text = await Network.Query("& \"$env:SystemRoot\\System32\\powercfg.exe\" /getactivescheme");
        return Guid.TryParse(Regex.Match(text, "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value, out var id) ? id : null;
    }

    public static async Task<bool> PlanActive() => await ActivePlan() == Ours;

    static async Task<bool> ApplyPower(Power power)
    {
        var saved = Read();
        var active = await ActivePlan();
        if (active == null) return false;
        var source = active == Ours ? saved.Plan : active;
        if (!power.MaxPerformance && !power.AllCores)
        {
            if (active == Ours && source == null) return false;
            var back = active == Ours ? Tool("powercfg.exe", $"/setactive {source}") : "";
            // наша схема может уже отсутствовать
            if (!await Run(back + Optional("powercfg.exe", $"/delete {Ours}"))) return false;
            Write(Read() with { Plan = null, Applied = null });
            return true;
        }
        if (source == null) return false;
        Write(saved with { Plan = source });
        // копия пересоздаётся каждый раз, чтобы снятые галочки действительно отменялись
        var script = (active == Ours ? Tool("powercfg.exe", $"/setactive {source}") : "") +
            Optional("powercfg.exe", $"/delete {Ours}") +
            Tool("powercfg.exe", $"/duplicatescheme {source} {Ours}") +
            Tool("powercfg.exe", $"/changename {Ours} 'LoopDNS Performance'");
        foreach (var mode in power.Battery ? new[] { "/setacvalueindex", "/setdcvalueindex" } : ["/setacvalueindex"])
        {
            if (power.MaxPerformance)
                script += Tool("powercfg.exe", $"{mode} {Ours} SUB_PROCESSOR PROCTHROTTLEMIN 100") +
                    Tool("powercfg.exe", $"{mode} {Ours} SUB_PROCESSOR PROCTHROTTLEMAX 100");
            if (power.AllCores)
                script += Tool("powercfg.exe", $"{mode} {Ours} SUB_PROCESSOR CPMINCORES 100") +
                    // второй класс ядер есть только у гибридных процессоров
                    Optional("powercfg.exe", $"{mode} {Ours} SUB_PROCESSOR CPMINCORES1 100");
        }
        if (!await Run(script + Tool("powercfg.exe", $"/setactive {Ours}"))) return false;
        Write(Read() with { Applied = power });
        return true;
    }

    /// отмеченные службы отключаются, снятые возвращаются, если их отключала программа
    public static async Task<string> Apply(IReadOnlySet<string> disable, Power? power)
    {
        var failed = new List<string>();
        foreach (var item in Services)
        {
            var saved = Read();
            var now = Startup(item.Name);
            if (now == null) continue;
            if (disable.Contains(item.Name))
            {
                if (now.Value.Start == 4) continue;
                var running = await Network.Query($"(Get-Service -Name {item.Name}).Status") == "Running";
                saved.Services.TryAdd(item.Name, new(now.Value.Start, now.Value.Delayed, running));
                Write(saved);
                if (!await Disable(item.Name)) failed.Add(item.Name);
            }
            else if (saved.Services.TryGetValue(item.Name, out var was))
            {
                if (await Enable(item.Name, was)) { saved.Services.Remove(item.Name); Write(saved); }
                else failed.Add(item.Name);
            }
        }
        if (power != null && !await ApplyPower(power)) failed.Add(T("Sys.Power"));
        return failed.Count == 0 ? T("Sys.Done") : T("Tune.Failed", string.Join(", ", failed));
    }

    public static Task<string> Restore() => Apply(new HashSet<string>(), new(false, false, false));
}
