using OreBench;

Console.OutputEncoding = System.Text.Encoding.UTF8;

const string Usage = "使い方: OreBench [sweep|emulate] [--long]\n  --long  約2分かけて測る(既定は約1分)。環境による誤差を減らしたいとき用";
bool isLong = args.Contains("--long");
string[] rest = args.Where(a => a != "--long").ToArray();
if (rest.Length > 1)
{
    Console.Error.WriteLine(Usage);
    return 1;
}

// 全項目を合わせた測定時間。どのモードでもこれを項目数で等分する
var budget = TimeSpan.FromMinutes(isLong ? 2 : 1);
int logical = Environment.ProcessorCount;

switch (rest.FirstOrDefault())
{
    case null:
        Console.WriteLine($"OreBench CPU  (論理プロセッサ数: {logical}, 測定時間: 約{budget.TotalMinutes:F0}分)");
        Print("シングル", CpuBenchmark.RunMedian(1, 5, budget / 2));
        Print("マルチ", CpuBenchmark.RunMedian(logical, 5, budget / 2));
        break;

    case "sweep": // スレッド数を変えて実測。1点が短くなりすぎないよう最大32点に間引く
        int step = (logical + 31) / 32;
        Table(Enumerable.Range(1, logical).Where(n => n == logical || n % step == 0).ToArray(), emulate: false);
        break;

    case "emulate": // 計算をスリープに置き換え、多コア環境での競合だけを再現
        Table([1, 8, 12, 16, 20, 24, 28, 32, 40, 48, 64, 128], emulate: true);
        break;

    default:
        Console.Error.WriteLine(Usage);
        return 1;
}
return 0;

static void Print(string name, CpuResult r) =>
    Console.WriteLine($"{name}: 有効 {r.EffectivePerSecond:N0} 回/秒  (総計算 {r.RawPerSecond:N0} 回/秒, 成功率 {r.SuccessRate:P1})");

void Table(int[] threadCounts, bool emulate)
{
    Console.WriteLine("threads    raw/s  effective/s  success  theory");
    foreach (int n in threadCounts)
    {
        var r = CpuBenchmark.Run(n, budget / threadCounts.Length, emulate);
        Console.WriteLine($"{n,7} {r.RawPerSecond,8:F0} {r.EffectivePerSecond,12:F0} {r.SuccessRate,8:P1} {SnapshotRing.TheoreticalSuccessRate(n),7:P1}");
    }
}
