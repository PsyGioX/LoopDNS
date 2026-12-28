// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using Microsoft.Win32;
using static LoopDNS.Loc;
namespace LoopDNS;

static class Network
{
    record Saved(Guid Id, string[] Dns);
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoopDNS");
    static readonly string Backup = Path.Combine(Dir, "backup.json");

    internal static List<Guid> Active() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up
            && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
            && n.GetIPProperties().GatewayAddresses.Count > 0)
        .Select(n => Guid.Parse(n.Id)).ToList();

    // пустой список = DNS выдаётся автоматически
    static string[] Static(Guid id) => new[] { "Tcpip", "Tcpip6" }.SelectMany(stack =>
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{stack}\Parameters\Interfaces\{id:B}");
        return ((key?.GetValue("NameServer") as string) ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
    }).ToArray();

    static List<Saved> Read() => File.Exists(Backup) ? JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(Backup)) ?? [] : [];

    // файл доступен пользователю, поэтому каждое значение проверяется заново
    static string List(IEnumerable<string> ips) => string.Join(",", ips.Select(i => $"'{IPAddress.Parse(i)}'"));

    internal static string For(Guid id, string body) =>
        $"$a = Get-NetAdapter | Where-Object {{ [guid]$_.InterfaceGuid -eq [guid]'{id}' }}; if ($a) {{ {body} }} else {{ $missing = $true }}; ";

    public static async Task<string> Apply(IReadOnlyList<IPAddress> ips, Action<string> log)
    {
        var active = Active();
        if (active.Count == 0) return T("Net.NoAdapter");
        // локальный прокси (WARP и похожие) сам управляет DNS и отменяет изменения
        if (active.Any(id => Static(id).Any(d => IPAddress.TryParse(d, out var a) && IPAddress.IsLoopback(a))))
            return T("Net.LocalProxy");
        log(T("Net.Saving"));
        var saved = Read();
        saved.AddRange(active.Where(id => saved.All(s => s.Id != id)).Select(id => new Saved(id, Static(id))).ToList());
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Backup + ".tmp", JsonSerializer.Serialize(saved));
        File.Move(Backup + ".tmp", Backup, true);
        log(T("Net.Changing"));
        var list = List(ips.Select(i => i.ToString()));
        var code = await Elevated(string.Concat(active.Select(id => For(id, $"Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ServerAddresses @({list})"))));
        Report(active, code, log);
        return code == 0 && active.All(id =>
        {
            // сравниваем адреса, а не строки: IPv6 можно записать по-разному
            var set = Static(id).Select(d => IPAddress.TryParse(d, out var a) ? a : null).ToList();
            return ips.All(set.Contains);
        }) ? T("Net.Applied", string.Join(", ", ips)) : T("Net.NotChanged");
    }

    public static async Task<string> Restore(Action<string> log)
    {
        var saved = Read();
        if (saved.Count == 0) return T("Net.NoBackup");
        log(T("Net.Restoring"));
        var code = await Elevated(string.Concat(saved.Select(s => For(s.Id,
            "Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ResetServerAddresses" +
            (s.Dns.Length > 0 ? $"; Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ServerAddresses @({List(s.Dns)})" : "")))));
        Report(saved.Select(s => s.Id), code, log);
        if (code != 0) return T("Net.RestoreFailed");
        File.Delete(Backup);
        return T("Net.Restored");
    }

    public static async Task<string> Auto(Action<string> log)
    {
        var active = Active();
        if (active.Count == 0) return T("Net.NoAdapter");
        log(T("Net.EnablingAuto"));
        var code = await Elevated(string.Concat(active.Select(id => For(id, "Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ResetServerAddresses"))));
        Report(active, code, log);
        return code == 0 ? T("Net.AutoOn") : T("Net.AutoFailed");
    }

    public static async Task<string> Flush(Action<string> log)
    {
        log(T("Net.Flushing"));
        // очистка кэша входит в каждый запуск Elevated
        var code = await Elevated("");
        if (lastError != "") log(T("Net.Windows", lastError));
        return code == 0 ? T("Net.Flushed") : T("Net.FlushFailed");
    }

    // читаем настройки из реестра после изменения: показываем факт, а не обещание
    static void Report(IEnumerable<Guid> ids, int? code, Action<string> log)
    {
        if (lastError != "") log(T("Net.Windows", lastError));
        if (code != 0 && lastError == "") log(T("Net.ExitCode", code));
        log(T("Net.Verifying"));
        var all = NetworkInterface.GetAllNetworkInterfaces();
        foreach (var id in ids)
        {
            var name = all.FirstOrDefault(a => Guid.Parse(a.Id) == id)?.Name ?? T("Net.AdapterMissing");
            var dns = Static(id);
            log($"• {name}: {(dns.Length > 0 ? string.Join(", ", dns) : T("Net.Automatic"))}");
        }
    }

    static string lastError = "";

    /// одна строка ответа PowerShell; пусто, если команда не удалась
    internal static async Task<string> Query(string command)
    {
        var exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var script = "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $env:PSModulePath = $PSHOME + '\\Modules'; " + command;
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        using var p = Process.Start(new ProcessStartInfo(exe, "-NoProfile -NonInteractive -EncodedCommand " + encoded)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        })!;
        var text = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return p.ExitCode == 0 ? text.Trim() : "";
    }

    // программа уже запущена с правами администратора, поэтому повторного запроса нет
    internal static async Task<int?> Elevated(string body)
    {
        lastError = "";
        var script = "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $env:PSModulePath = $PSHOME + '\\Modules'; $missing = $false; " +
            "try { " + body + "Clear-DnsClientCache; if ($missing) { exit 2 } } " +
            "catch { [Console]::Error.Write($_.Exception.Message); exit 1 }";
        var exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + script));
        using var p = Process.Start(new ProcessStartInfo(exe, "-NoProfile -NonInteractive -EncodedCommand " + encoded)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, StandardErrorEncoding = System.Text.Encoding.UTF8
        })!;
        lastError = (await p.StandardError.ReadToEndAsync()).Trim();
        await p.WaitForExitAsync();
        // текст не передаётся в скрипт: апостроф в переводе сломал бы команду
        if (p.ExitCode == 2 && lastError == "") lastError = T("Net.AdapterMissing");
        return p.ExitCode;
    }
}
