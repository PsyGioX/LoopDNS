// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using Microsoft.Win32;
namespace LoopDNS;

static class Network
{
    record Saved(Guid Id, string[] Dns);
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoopDNS");
    static readonly string Backup = Path.Combine(Dir, "backup.json");

    static List<Guid> Active() => NetworkInterface.GetAllNetworkInterfaces()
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

    static string For(Guid id, string body) =>
        $"$a = Get-NetAdapter | Where-Object {{ [guid]$_.InterfaceGuid -eq [guid]'{id}' }}; if ($a) {{ {body} }} else {{ $missing = $true }}; ";

    public static async Task<string> Apply(IPAddress ip)
    {
        var active = Active();
        if (active.Count == 0) return "Нет активного сетевого адаптера.";
        var existed = File.Exists(Backup);
        var saved = Read();
        saved.AddRange(active.Where(id => saved.All(s => s.Id != id)).Select(id => new Saved(id, Static(id))).ToList());
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Backup + ".tmp", JsonSerializer.Serialize(saved));
        File.Move(Backup + ".tmp", Backup, true);
        var code = await Elevated(string.Concat(active.Select(id => For(id, $"$a | Set-DnsClientServerAddress -ServerAddresses '{ip}'"))));
        if (code == null && !existed) File.Delete(Backup);
        return code == 0 ? $"DNS {ip} применён." : "DNS не применён полностью.";
    }

    public static async Task<string> Restore()
    {
        var saved = Read();
        if (saved.Count == 0) return "Нечего возвращать: копии настроек нет.";
        var code = await Elevated(string.Concat(saved.Select(s => For(s.Id,
            "$a | Set-DnsClientServerAddress -ResetServerAddresses" +
            (s.Dns.Length > 0 ? $"; $a | Set-DnsClientServerAddress -ServerAddresses @({List(s.Dns)})" : "")))));
        if (code != 0) return "Вернуть всё не удалось, копия настроек сохранена.";
        File.Delete(Backup);
        return "Прежние настройки DNS восстановлены.";
    }

    public static async Task<string> Auto()
    {
        var active = Active();
        if (active.Count == 0) return "Нет активного сетевого адаптера.";
        var code = await Elevated(string.Concat(active.Select(id => For(id, "$a | Set-DnsClientServerAddress -ResetServerAddresses"))));
        return code == 0 ? "Включён автоматический DNS." : "Не получилось изменить DNS.";
    }

    static async Task<int?> Elevated(string body)
    {
        var script = "$ErrorActionPreference = 'Stop'; $env:PSModulePath = $PSHOME + '\\Modules'; $missing = $false; " +
            "try { " + body + "Clear-DnsClientCache; if ($missing) { exit 2 } } catch { exit 1 }";
        var exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "-NoProfile -NonInteractive -EncodedCommand " + encoded)
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception) { return null; }
    }
}
