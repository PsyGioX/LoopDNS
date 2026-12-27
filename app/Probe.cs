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
        return new(Median(ok), ok.Min(), ok.Max(), Jitter(ok), 100.0 * (sent - ok.Count) / sent);
    }

    /// warmup: первый запрос каждого домена не считается, чтобы сервер успел положить ответ в кэш
    public static DnsStats Dns(Func<string, double> ask, IReadOnlyList<string> domains, int rounds, CancellationToken token, bool warmup = false, int pauseMs = 0)
    {
        if (warmup)
        {
            var answered = false;
            for (var i = 0; i < domains.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                if (ask(domains[i]) >= 0) answered = true;
                else if (!answered && i >= 2) return new(-1, 0, 100);
            }
        }
        var ok = new List<double>();
        var sent = 0;
        // разные сайты отвечают за разное время, поэтому джиттер считается по каждому отдельно
        var last = new Dictionary<string, double>();
        var changes = new List<double>();
        for (var r = 0; r < rounds; r++)
            foreach (var d in domains)
            {
                token.ThrowIfCancellationRequested();
                // пауза, чтобы сервер не принял серию запросов за атаку и не начал их отбрасывать
                if (sent > 0 && pauseMs > 0) token.WaitHandle.WaitOne(pauseMs);
                var ms = ask(d);
                sent++;
                if (ms >= 0)
                {
                    ok.Add(ms);
                    if (last.TryGetValue(d, out var before)) changes.Add(Math.Abs(ms - before));
                    last[d] = ms;
                }
                else if (ok.Count == 0 && sent >= 3) return new(-1, 0, 100); // мёртвый сервер
            }
        if (ok.Count == 0) return new(-1, 0, 100);
        return new(Median(ok), changes.Count == 0 ? 0 : Median(changes), 100.0 * (sent - ok.Count) / sent);
    }

    /// середина ряда: один случайный всплеск не портит результат, в отличие от среднего
    public static double Median(IReadOnlyList<double> v)
    {
        var s = v.Order().ToList();
        return (s[(s.Count - 1) / 2] + s[s.Count / 2]) / 2;
    }

    /// порядок «по оценке»: сначала оценка, внутри одной оценки сумма Score; меньше = лучше
    public static double Rank(int grade, double score) => (3 - grade) * 1_000_000 + score;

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
            if (p < 60 && jitter < 15 && loss <= 7) return 2;
            return p < 100 && jitter < 30 && loss <= 10 ? 1 : 0;
        }
        if (answer < 40 && jitter < 10 && loss == 0) return 3;
        if (answer < 80 && jitter < 30 && loss <= 7) return 2;
        return answer < 150 && loss <= 15 ? 1 : 0;
    }

    /// поле CSV; защита от формул, потому что названия приходят из чужого каталога
    public static string Csv(string v)
    {
        if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }
}
