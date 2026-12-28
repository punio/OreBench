using System.Runtime.InteropServices;

namespace OreBench;

/// <summary>
/// 直近 <see cref="Versions"/> 世代だけを保持する共有スロット群。
/// トランザクションは開始時に世代番号を取り、終了時にその世代がまだ残っていれば成功する。
/// 実行中に他スレッドが世代を進めすぎると "snapshot too old" で失敗し、計算は捨てられる。
///
/// N スレッドが同時に走ると、1回の実行中に他の N-1 スレッドがほぼ1回ずつ開始するので、
/// 成功率は P(Binomial(N-1, 1/Slots) &lt; Versions)。有効スループット N×成功率 は
/// 4スロット・8世代のとき N=24 で最大になり、それ以上では下がる。
/// 成功率はスレッド数だけで決まり、CPUの速さには依存しない。
/// </summary>
sealed class SnapshotRing
{
    public const int Slots = 4;
    public const int Versions = 8;

    // 偽共有を避けるため1スロットを128バイトに広げる
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    struct Slot { [FieldOffset(64)] public long Version; }

    readonly Slot[] _slots = new Slot[Slots];

    public long Begin(int slot) => Interlocked.Increment(ref _slots[slot].Version);

    public bool TryCommit(int slot, long version) =>
        Volatile.Read(ref _slots[slot].Version) - version < Versions;

    public static double TheoreticalSuccessRate(int threads)
    {
        const double p = 1.0 / Slots;
        int n = threads - 1;
        double term = Math.Pow(1 - p, n), sum = 0;
        for (int k = 0; k < Versions && k <= n; k++)
        {
            sum += term;
            term *= (double)(n - k) / (k + 1) * p / (1 - p);
        }
        return sum;
    }
}
