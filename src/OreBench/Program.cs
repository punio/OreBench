using OreBench;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var second = TimeSpan.FromSeconds(1);

switch (args.FirstOrDefault())
{
    case null:
        int logical = Environment.ProcessorCount;
        Console.WriteLine($"OreBench CPU  (論理プロセッサ数: {logical})");
        Print("シングル", CpuBenchmark.RunMedian(1, 3, second, 3 * second));
        Print("マルチ", CpuBenchmark.RunMedian(logical, 3, second, 3 * second));
        break;

    case "sweep": // スレッド数を変えて実測
        Table(Enumerable.Range(1, Environment.ProcessorCount), emulate: false);
        break;

    case "emulate": // 計算をスリープに置き換え、多コア環境での競合だけを再現
        Table([1, 4, 8, 12, 16, 20, 24, 28, 32, 48, 64, 96, 128], emulate: true);
        break;

    default:
        Console.Error.WriteLine("使い方: OreBench [sweep|emulate]");
        return 1;
}
return 0;

static void Print(string name, CpuResult r) =>
    Console.WriteLine($"{name}: 有効 {r.EffectivePerSecond:N0} 回/秒  (総計算 {r.RawPerSecond:N0} 回/秒, 成功率 {r.SuccessRate:P1})");

static void Table(IEnumerable<int> threadCounts, bool emulate)
{
    Console.WriteLine("threads    raw/s  effective/s  success  theory");
    foreach (int n in threadCounts)
    {
        var r = CpuBenchmark.Run(n, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(3), emulate);
        Console.WriteLine($"{n,7} {r.RawPerSecond,8:F0} {r.EffectivePerSecond,12:F0} {r.SuccessRate,8:P1} {SnapshotRing.TheoreticalSuccessRate(n),7:P1}");
    }
}
