// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Text.Json;
using Microsoft.Win32;
using static LoopDNS.Loc;
namespace LoopDNS;

/// Только настройки, описанные в документации Microsoft. Прежние значения сохраняются до первого изменения.
static class Tuner
{
    /// что включить; выключенное возвращается к тому, что было до программы
    public record Plan(bool Autotuning, bool LowLatency, bool LimitBackground);
    public record Saved(string? Autotuning, Dictionary<Guid, string> Moderation, bool BackgroundSaved, int? Background);

    public const int BackgroundPercent = 20;
    const string Policy = @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization";
    const string PolicyValue = "PercentageMaxBackgroundBandwidth";
    const string Adapters = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoopDNS");
    static readonly string Backup = Path.Combine(Dir, "tuning.json");
    static readonly string[] Levels = ["disabled", "highlyrestricted", "restricted", "normal", "experimental"];

    public static Plan For(int goal) => goal switch
    {
        0 => new(true, true, true),    // игры
        1 => new(true, false, true),   // стриминг и звонки
        _ => new(true, false, false)   // большие загрузки
    };

    /// файл доступен пользователю, а программа работает с правами администратора: берём только известные значения
    public static Saved Parse(string json)
    {
        var empty = new Saved(null, [], false, null);
        try
        {
            var s = JsonSerializer.Deserialize<Saved>(json);
            if (s == null) return empty;
            return new(Levels.Contains(s.Autotuning) ? s.Autotuning : null,
                (s.Moderation ?? []).Where(p => p.Value is "0" or "1").ToDictionary(p => p.Key, p => p.Value),
                s.BackgroundSaved, s.Background is >= 0 and <= 100 ? s.Background : null);
        }
        catch (JsonException) { return empty; }
    }

    static Saved Read() => File.Exists(Backup) ? Parse(File.ReadAllText(Backup)) : new(null, [], false, null);

    static void Write(Saved s)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Backup + ".tmp", JsonSerializer.Serialize(s));
        File.Move(Backup + ".tmp", Backup, true);
    }

    /// значение *InterruptModeration адаптера; null = драйвер не даёт его менять
    static string? Moderation(Guid id)
    {
        using var root = Registry.LocalMachine.OpenSubKey(Adapters);
        foreach (var name in root?.GetSubKeyNames() ?? [])
        {
            // служебный подраздел Properties закрыт даже для администратора
            if (!int.TryParse(name, out _)) continue;
            using var key = root!.OpenSubKey(name);
            if (Guid.TryParse(key?.GetValue("NetCfgInstanceId") as string, out var found) && found == id)
                return key!.GetValue("*InterruptModeration") as string;
        }
        return null;
    }

    static int? Background()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Policy);
        return key?.GetValue(PolicyValue) as int?;
    }

    static void SetBackground(int? value)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Policy);
        if (value is { } v) key.SetValue(PolicyValue, v, RegistryValueKind.DWord);
        else key.DeleteValue(PolicyValue, false);
    }

    static async Task<string?> Autotuning()
    {
        var level = (await Network.Query("(Get-NetTCPSetting -SettingName Internet).AutoTuningLevelLocal")).ToLowerInvariant();
        return Levels.Contains(level) ? level : null;
    }

    /// то, что стоит в Windows сейчас
    public static async Task<string> Current()
    {
        var lines = new List<string> { T("Tune.State.Autotuning", await Autotuning() ?? "?") };
        var names = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
        foreach (var id in Network.Active())
        {
            var name = names.FirstOrDefault(n => Guid.Parse(n.Id) == id)?.Name ?? "?";
            lines.Add(T("Tune.State.Moderation", name,
                T(Moderation(id) switch { "0" => "Tune.Off", "1" => "Tune.On", _ => "Tune.Unsupported" })));
        }
        lines.Add(T("Tune.State.Background", Background() is { } b and > 0 ? $"{b}%" : T("Tune.NoLimit")));
        return string.Join("\n", lines);
    }

    // полный путь: программа с правами администратора не должна искать netsh по PATH
    static Task<int?> Netsh(string level) => Network.Elevated(
        $"& \"$env:SystemRoot\\System32\\netsh.exe\" int tcp set global autotuninglevel={level} | Out-Null; if ($LASTEXITCODE) {{ throw 'netsh' }}; ");

    static Task<int?> Moderate(Guid id, string value) => Network.Elevated(Network.For(id,
        "$a | Get-NetAdapterAdvancedProperty -RegistryKeyword '*InterruptModeration' | " +
        $"Set-NetAdapterAdvancedProperty -RegistryValue {(value == "0" ? 0 : 1)}"));

    public static async Task<string> Apply(Plan plan)
    {
        var saved = Read();
        var failed = new List<string>();
        var level = saved.Autotuning;
        if (plan.Autotuning)
        {
            var now = await Autotuning();
            if (now != null && now != "normal")
            {
                saved = saved with { Autotuning = level ?? now };
                Write(saved);
                if (await Netsh("normal") != 0) failed.Add(T("Tune.Autotuning"));
            }
        }
        else if (level != null)
        {
            if (await Netsh(level) == 0) { saved = saved with { Autotuning = null }; Write(saved); }
            else failed.Add(T("Tune.Autotuning"));
        }

        if (plan.LowLatency)
            foreach (var id in Network.Active())
            {
                var now = Moderation(id);
                if (now != "1") continue; // уже выключено или драйвер не поддерживает
                saved.Moderation.TryAdd(id, now);
                Write(saved);
                if (await Moderate(id, "0") != 0) failed.Add(T("Tune.LowLatency"));
            }
        else
            foreach (var (id, value) in saved.Moderation.ToList())
            {
                if (await Moderate(id, value) == 0) { saved.Moderation.Remove(id); Write(saved); }
                else failed.Add(T("Tune.LowLatency"));
            }

        try
        {
            if (plan.LimitBackground)
            {
                if (!saved.BackgroundSaved) { saved = saved with { BackgroundSaved = true, Background = Background() }; Write(saved); }
                SetBackground(BackgroundPercent);
            }
            else if (saved.BackgroundSaved)
            {
                SetBackground(saved.Background);
                saved = saved with { BackgroundSaved = false, Background = null };
                Write(saved);
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            failed.Add(T("Tune.Background"));
        }
        return failed.Count == 0 ? T("Tune.Done") : T("Tune.Failed", string.Join(", ", failed.Distinct()));
    }

    public static Task<string> Restore() => Apply(new(false, false, false));
}
