using System.Runtime.InteropServices;

namespace OreBench;

/// <summary>
/// 直近の数世代だけを保持する共有スロット群。
/// トランザクションは開始時に世代番号を取り、終了時にその世代がまだ残っていれば成功する。
/// 実行中に他スレッドが世代を進めすぎると "snapshot too old" で失敗し、計算は捨てられる。
///
/// N スレッドが同時に走ると、1回の実行中に他の N-1 スレッドがほぼ1回ずつ開始するので、
/// 成功率は P(Binomial(N-1, 1/Slots) &lt; 世代数)。
/// 世代数は、頂点に指定したスレッド数で成功率が95%以上になる最小の値にする。
/// 既定の24スレッドでは16世代になり、24スレッドで約95%、32スレッドでは半分が無効になる。
/// 2スロットなのは、7900X の実測(SMT分の伸びが小さい)に合わせたため。
/// 成功率はスレッド数だけで決まり、CPUの速さには依存しない。
/// </summary>
sealed class SnapshotRing
{
    public const int Slots = 2;
    public const int DefaultPeakThreads = 24;
    public const int MaxPeakThreads = 512;
    const double PeakSuccessRate = 0.95;

    // 偽共有を避けるため1スロットを128バイトに広げる
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    struct Slot { [FieldOffset(64)] public long Version; }

    readonly Slot[] _slots = new Slot[Slots];
    readonly int _versions;

    /// <param name="peakThreads">スコアの頂点にするスレッド数。これを超えると無効になる計算が増えていく。</param>
    public SnapshotRing(int peakThreads) => _versions = VersionsFor(peakThreads);

    public long Begin(int slot) => Interlocked.Increment(ref _slots[slot].Version);

    public bool TryCommit(int slot, long version) =>
        Volatile.Read(ref _slots[slot].Version) - version < _versions;

    public static int VersionsFor(int peakThreads)
    {
        int versions = 1;
        while (SuccessRate(peakThreads, versions) < PeakSuccessRate) versions++;
        return versions;
    }

    public static double TheoreticalSuccessRate(int threads, int peakThreads) =>
        SuccessRate(threads, VersionsFor(peakThreads));

    static double SuccessRate(int threads, int versions)
    {
        const double p = 1.0 / Slots;
        int n = threads - 1;
        double term = Math.Pow(1 - p, n), sum = 0;
        for (int k = 0; k < versions && k <= n; k++)
        {
            sum += term;
            term *= (double)(n - k) / (k + 1) * p / (1 - p);
        }
        return sum;
    }
}
