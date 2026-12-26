// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
namespace LoopDNS;

/// Замеры и оценка. Без интерфейса и сети: сами запросы передаются снаружи.
public static class Probe
{
    public record PingStats(double Avg, double Min, double Max, double Jitter, double Loss);
    public record DnsStats(double Avg, double Jitter, double Loss);

    /// null = сервер не ответил ни разу (часто ICMP просто закрыт)
    public static PingStats? Ping(Func<double> echo, int count, int pauseMs, CancellationToken token)
    {
        var ok = new List<double>();
        var sent = 0;
        while (sent < count)
        {
            token.ThrowIfCancellationRequested();
            var ms = echo();
            sent++;
            if (ms >= 0) ok.Add(ms);
            else if (ok.Count == 0 && sent >= 3) break;
            if (sent < count && pauseMs > 0) token.WaitHandle.WaitOne(pauseMs);
        }
        if (ok.Count == 0) return null;
        return new(ok.Average(), ok.Min(), ok.Max(), Jitter(ok), 100.0 * (sent - ok.Count) / sent);
    }

    public static DnsStats Dns(Func<string, double> ask, IReadOnlyList<string> domains, int rounds, CancellationToken token)
    {
        var ok = new List<double>();
        var sent = 0;
        for (var r = 0; r < rounds; r++)
            foreach (var d in domains)
            {
                token.ThrowIfCancellationRequested();
                var ms = ask(d);
                sent++;
                if (ms >= 0) ok.Add(ms);
                else if (ok.Count == 0 && sent >= 2) return new(-1, 0, 100); // мёртвый сервер
            }
        if (ok.Count == 0) return new(-1, 0, 100);
        return new(ok.Average(), Jitter(ok), 100.0 * (sent - ok.Count) / sent);
    }

    /// средняя разница между соседними замерами
    public static double Jitter(IReadOnlyList<double> v) =>
        v.Count < 2 ? 0 : v.Zip(v.Skip(1), (a, b) => Math.Abs(b - a)).Average();

    /// меньше = лучше
    public static double Score(bool gaming, double answer, double? ping, double jitter, double loss) =>
        gaming ? answer + (ping ?? answer) + jitter * 2 + loss * 10 : answer + jitter + loss * 10;

    /// 3 отлично, 2 хорошо, 1 средне, 0 слабо
    public static int Grade(bool gaming, double answer, double? ping, double jitter, double loss)
    {
        if (gaming)
        {
            var p = ping ?? answer;
            if (p < 30 && jitter < 5 && loss == 0) return 3;
            if (p < 60 && jitter < 15 && loss <= 5) return 2;
            return p < 100 && jitter < 30 && loss <= 10 ? 1 : 0;
        }
        if (answer < 40 && loss == 0) return 3;
        if (answer < 80 && loss <= 20) return 2;
        return answer < 150 && loss <= 35 ? 1 : 0;
    }

    /// поле CSV; защита от формул, потому что названия приходят из чужого каталога
    public static string Csv(string v)
    {
        if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }
}
