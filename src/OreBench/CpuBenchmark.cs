using System.Diagnostics;

namespace OreBench;

/// <param name="Attempts">実行した計算の総数(純粋な計算性能)</param>
/// <param name="Commits">そのうち有効だった数(スコアの対象)</param>
readonly record struct CpuResult(int Threads, long Attempts, long Commits, double Seconds)
{
    public double RawPerSecond => Attempts / Seconds;
    public double EffectivePerSecond => Commits / Seconds;
    public double SuccessRate => Attempts == 0 ? 0 : (double)Commits / Attempts;
}

static class CpuBenchmark
{
    static double _sink;

    /// <param name="total">所要時間。最初の2割はウォームアップで、集計しない。</param>
    /// <param name="emulate">
    /// 計算の代わりにスリープする。手元のコア数より多いスレッドの競合を確かめる開発用で、性能値に意味はない。
    /// </param>
    public static CpuResult Run(int threads, TimeSpan total, bool emulate = false)
    {
        var warmup = total * 0.2;
        var duration = total - warmup;
        var ring = new SnapshotRing();
        var attempts = new long[threads];
        var commits = new long[threads];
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
                long tried = 0, committed = 0;
                double sum = 0;
                ready.SignalAndWait();
                while (true)
                {
                    int before = Volatile.Read(ref phase);
                    if (before == 2) break;
                    int slot = rng.Next(SnapshotRing.Slots);
                    long version = ring.Begin(slot);
                    if (emulate) Thread.Sleep(20); else sum += kernel.Run();
                    bool ok = ring.TryCommit(slot, version);
                    // 測定区間に収まったものだけ数える
                    if (before == 1 && Volatile.Read(ref phase) == 1)
                    {
                        tried++;
                        if (ok) committed++;
                    }
                }
                attempts[id] = tried;
                commits[id] = committed;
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
        return new CpuResult(threads, attempts.Sum(), commits.Sum(), seconds);
    }

    /// <summary>複数回測り、有効スループットが中央値の回を返す。</summary>
    public static CpuResult RunMedian(int threads, int runs, TimeSpan total) =>
        Enumerable.Range(0, runs)
            .Select(_ => Run(threads, total / runs))
            .OrderBy(r => r.EffectivePerSecond)
            .ElementAt(runs / 2);
}
