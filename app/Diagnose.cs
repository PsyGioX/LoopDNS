// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Net;
using System.Net.Sockets;
namespace LoopDNS;

/// Прямой запрос средствами .NET, чтобы отличить сбой сети от сбоя самой программы.
public static class Diagnose
{
    /// "OK" или название сетевой ошибки
    public static async Task<string> Udp(string ip)
    {
        try
        {
            var server = IPAddress.Parse(ip);
            using var udp = new UdpClient(server.AddressFamily);
            udp.Connect(server, 53);
            using var timeout = new CancellationTokenSource(2500);
            await udp.SendAsync(Provider.Query(0x4C44, "example.com"), timeout.Token);
            await udp.ReceiveAsync(timeout.Token);
            return "OK";
        }
        catch (OperationCanceledException) { return "TimedOut"; }
        catch (SocketException e) { return e.SocketErrorCode.ToString(); }
    }
}
