// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
namespace LoopDNS;

/// Задержка в простое и под нагрузкой («bufferbloat»). Нагрузку дают серверы теста скорости Cloudflare.
public static class LoadTest
{
    public record Result(double Idle, double Download, double Upload, double DownMbit, double UpMbit);

    const string Target = "1.1.1.1";
    const string Down = "https://speed.cloudflare.com/__down?bytes=25000000";
    const string Up = "https://speed.cloudflare.com/__up";
    const int Seconds = 8, Streams = 4;
    const long MaxBytes = 300_000_000;

    /// прибавка задержки под нагрузкой: 0 мала, 1 заметна, 2 велика. Границы выбраны для этой программы.
    public static int Verdict(double idle, double download, double upload)
    {
        var added = Math.Max(download, upload) - idle;
        return added < 30 ? 0 : added < 100 ? 1 : 2;
    }

    /// null = пинг или нагрузка не прошли, и показывать нечего
    public static async Task<Result?> Run(Action<int> stage, CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        stage(1);
        var idle = await Ping(TimeSpan.FromSeconds(4), token);
        stage(2);
        var (down, downBytes, downTime) = await Loaded(http, false, token);
        stage(3);
        var (up, upBytes, upTime) = await Loaded(http, true, token);
        if (idle < 0 || down < 0 || up < 0 || downBytes == 0 || upBytes == 0) return null;
        return new(idle, down, up, downBytes * 8 / 1e6 / downTime, upBytes * 8 / 1e6 / upTime);
    }

    static async Task<double> Ping(TimeSpan time, CancellationToken token, Task? load = null)
    {
        using var ping = new System.Net.NetworkInformation.Ping();
        var all = new List<double>();
        var clock = Stopwatch.StartNew();
        // когда нагрузка кончилась раньше срока, пинг уже ничего не показывает
        while (clock.Elapsed < time && load?.IsCompleted != true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(Target, 1500);
                if (reply.Status == IPStatus.Success) all.Add(reply.RoundtripTime);
            }
            catch (PingException) { }
            await Task.Delay(200, token);
        }
        return all.Count == 0 ? -1 : Probe.Median(all);
    }

    static async Task<(double, long, double)> Loaded(HttpClient http, bool upload, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(TimeSpan.FromSeconds(Seconds));
        long total = 0;
        var clock = Stopwatch.StartNew();
        var streams = Enumerable.Range(0, Streams).Select(async _ =>
        {
            var buffer = new byte[65536];
            // кусок отдачи растёт: медленный канал успеет отправить хоть что-то, быстрый загрузится целиком
            var size = 100_000;
            try
            {
                while (!stop.IsCancellationRequested && Interlocked.Read(ref total) < MaxBytes)
                {
                    if (upload)
                    {
                        var started = clock.Elapsed;
                        using var sent = await http.PostAsync(Up, new ByteArrayContent(new byte[size]), stop.Token);
                        if (!sent.IsSuccessStatusCode) return;
                        Interlocked.Add(ref total, size);
                        if (size < 4_000_000 && (clock.Elapsed - started).TotalSeconds < 1) size *= 2;
                        continue;
                    }
                    using var response = await http.GetAsync(Down, HttpCompletionOption.ResponseHeadersRead, stop.Token);
                    if (!response.IsSuccessStatusCode) return;
                    using var body = await response.Content.ReadAsStreamAsync(stop.Token);
                    int n;
                    while ((n = await body.ReadAsync(buffer, stop.Token)) > 0) Interlocked.Add(ref total, n);
                }
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { }
        }).ToList();
        var load = Task.WhenAll(streams);
        // первая секунда уходит на разгон соединений
        await Task.Delay(1000, token);
        var latency = await Ping(TimeSpan.FromSeconds(Seconds - 1), token, load);
        await load;
        var elapsed = Math.Min(clock.Elapsed.TotalSeconds, Seconds);
        token.ThrowIfCancellationRequested();
        return (latency, total, elapsed);
    }
}
