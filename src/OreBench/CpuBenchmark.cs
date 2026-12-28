using System.Diagnostics;

namespace OreBench;

/// <param name="Attempts">実行した計算の総数(純粋な計算性能)</param>
/// <param name="Commits">そのうち有効だった数(スコアの対象)</param>
/// <param name="TooOld">世代が古くなって無効になった数。TooFast と重複することがある</param>
/// <param name="TooFast">速すぎて時間を測れず無効になった数</param>
readonly record struct CpuResult(
    int Threads,
    long Attempts,
    long Commits,
    long TooOld,
    long TooFast,
    double Seconds)
{
    public double RawPerSecond => Attempts / Seconds;
    public double EffectivePerSecond => Commits / Seconds;
    public double SuccessRate => Rate(Commits);
    public double SnapshotRate => Rate(Attempts - TooOld);
    public double ClockRate => Rate(Attempts - TooFast);

    double Rate(long count) => Attempts == 0 ? 0 : (double)count / Attempts;
}

static class CpuBenchmark
{
    static double _sink;

    /// <param name="total">所要時間。最初の2割はウォームアップで、集計しない。</param>
    /// <param name="peakThreads">スコアの頂点にするスレッド数。<see cref="SnapshotRing"/> を参照。</param>
    /// <param name="peakSpeed">スコアの頂点にする速さ。<see cref="CoarseClock"/> を参照。</param>
    /// <param name="emulate">
    /// 計算の代わりにスリープする。手元のコア数より多いスレッドの競合を確かめる開発用で、性能値に意味はない。
    /// </param>
    public static CpuResult Run(
        int threads,
        TimeSpan total,
        int peakThreads,
        double peakSpeed,
        bool emulate = false)
    {
        var warmup = total * 0.2;
        var duration = total - warmup;
        var ring = new SnapshotRing(peakThreads);
        var clock = new CoarseClock(threads, peakSpeed);
        var attempts = new long[threads];
        var commits = new long[threads];
        var tooOld = new long[threads];
        var tooFast = new long[threads];
        int phase = 0; // 0: ウォームアップ, 1: 測定, 2: 終了
        using var ready = new Barrier(threads + 1);

        var workers = new Thread[threads];
        for (int t = 0; t < threads; t++)
        {
            int id = t;
            workers[t] = new Thread(() =>
            {
                var kernel = new MatrixKernel(id + 1);
                var rng = new Random(id + 1000);
                long tried = 0, committed = 0, old = 0, fast = 0;
                double sum = 0;
                ready.SignalAndWait();
                while (true)
                {
                    int before = Volatile.Read(ref phase);
                    if (before == 2) break;
                    int slot = rng.Next(SnapshotRing.Slots);
                    long version = ring.Begin(slot);
                    long began = Stopwatch.GetTimestamp();
                    if (emulate) Thread.Sleep(20); else sum += kernel.Run();
                    bool measurable = clock.IsMeasurable(began, Stopwatch.GetTimestamp());
                    bool fresh = ring.TryCommit(slot, version);
                    // 測定区間に収まったものだけ数える
                    if (before == 1 && Volatile.Read(ref phase) == 1)
                    {
                        tried++;
                        if (fresh && measurable) committed++;
                        if (!fresh) old++;
                        if (!measurable) fast++;
                    }
                }
                attempts[id] = tried;
                commits[id] = committed;
                tooOld[id] = old;
                tooFast[id] = fast;
                lock (ring) _sink += sum;
            }) { IsBackground = true };
            workers[t].Start();
        }

        ready.SignalAndWait();
        Thread.Sleep(warmup);
        long start = Stopwatch.GetTimestamp();
        Volatile.Write(ref phase, 1);
        Thread.Sleep(duration);
        Volatile.Write(ref phase, 2);
        double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        foreach (var w in workers) w.Join();
        return new CpuResult(
            threads,
            attempts.Sum(),
            commits.Sum(),
            tooOld.Sum(),
            tooFast.Sum(),
            seconds);
    }
}
