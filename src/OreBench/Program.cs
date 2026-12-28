using OreBench;

Console.OutputEncoding = System.Text.Encoding.UTF8;

string usage = $"""
    使い方: OreBench [sweep|emulate|clock|shot2d <file.bmp>|shot3d <file.bmp>] [--long] [--peak N] [--peak-speed R]
      --long          約2分かけて測る(既定は約1分)。環境による誤差を減らしたいとき用
      --peak N        スコアの頂点にするスレッド数(1~{SnapshotRing.MaxPeakThreads}、既定は{SnapshotRing.DefaultPeakThreads})
      --peak-speed R  スコアの頂点にする速さ。作者のPCを1とする({CoarseClock.MinPeakSpeed}~{CoarseClock.MaxPeakSpeed}、既定は{CoarseClock.DefaultPeakSpeed})
    """;
bool isLong = false;
int peak = SnapshotRing.DefaultPeakThreads;
double peakSpeed = CoarseClock.DefaultPeakSpeed;
string? mode = null;
string shotPath = "";
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--long") isLong = true;
    else if (args[i] == "--peak" && i + 1 < args.Length &&
        int.TryParse(args[i + 1], out peak) && peak is >= 1 and <= SnapshotRing.MaxPeakThreads)
    {
        i++;
    }
    else if (args[i] == "--peak-speed" && i + 1 < args.Length &&
        double.TryParse(args[i + 1], out peakSpeed) && peakSpeed is >= CoarseClock.MinPeakSpeed and <= CoarseClock.MaxPeakSpeed)
    {
        i++;
    }
    else if (mode == null && args[i] is "sweep" or "emulate" or "clock") mode = args[i];
    else if (mode == null && args[i] is "shot2d" or "shot3d" && i + 1 < args.Length)
    {
        mode = args[i];
        shotPath = args[++i];
    }
    else
    {
        Console.Error.WriteLine(usage);
        return 1;
    }
}

// 全項目を合わせた測定時間。どのモードでもこれを項目数で等分する
var budget = TimeSpan.FromMinutes(isLong ? 2 : 1);
int logical = Environment.ProcessorCount;
var options = new BenchmarkOptions(budget, peak, peakSpeed);

switch (mode)
{
    case null:
        Console.WriteLine($"OreBench  (論理プロセッサ数: {logical}, 測定時間: 約{budget.TotalMinutes:F0}分, 頂点: {peak}スレッド・作者のPCの{peakSpeed}倍速)");
        MeasureAll();
        break;

    case "sweep": // スレッド数を変えて実測。1点が短くなりすぎないよう最大32点に間引く
        int step = (logical + 31) / 32;
        Table(Enumerable.Range(1, logical).Where(n => n == logical || n % step == 0).ToArray(), emulate: false);
        break;

    case "emulate": // 計算をスリープに置き換え、多コア環境での競合だけを再現
        Table([1, 8, 12, 16, 20, 24, 28, 32, 40, 48, 64, 128], emulate: true);
        break;

    case "clock": // 計算はせず、速さごとにそれぞれの仕組みの有効率だけを求める
        ClockTable();
        break;

    case "shot2d": // 絵を1枚だけ描いて保存する
    case "shot3d":
        return SaveShot(is3D: mode == "shot3d") ? 0 : 1;
}
return 0;

void MeasureAll()
{
    var suite = new BenchmarkSuite(options);
    var results = new List<BenchmarkResult>();
    foreach (var kind in BenchmarkSuite.Kinds)
    {
        var r = suite.Measure(kind, CancellationToken.None);
        results.Add(r);
        string name = BenchmarkSuite.GetName(kind);
        if (r.Error != null)
        {
            Console.Error.WriteLine($"{name}: 測定できませんでした ({r.Error})");
            continue;
        }
        Console.WriteLine($"{name}: {r.Score:N0}点  (有効 {r.Valid:N1} {r.Unit}, 総数 {r.Raw:N1} {r.Unit}, 成功率 {r.SuccessRate:P1}, {r.Note})");
    }
    if (BenchmarkSuite.GetTotal(results) is not { } total) return;

    Console.WriteLine();
    Console.WriteLine($"総合: {total.Score:N0}点  (リミッター解除: {total.UnlockedScore:N0}点)");
    var entries = Rival.All
        .Select(x => (Name: $"{x.Cpu} + {x.Gpu} (推定)", Total: x.Estimate(options)))
        .Append((Name: "このPC", Total: total))
        .ToList();
    PrintRanking("ランキング", x => x.Score);
    PrintRanking("ランキング (リミッター解除)", x => x.UnlockedScore);

    void PrintRanking(string title, Func<BenchmarkTotal, double> getScore)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        int rank = 1;
        foreach (var (name, score) in entries.Select(x => (x.Name, Score: getScore(x.Total))).OrderByDescending(x => x.Score))
        {
            Console.WriteLine($"{rank++}. {score,9:N0}  {name}");
        }
    }
}

void Table(int[] threadCounts, bool emulate)
{
    Console.WriteLine($"頂点: {peak}スレッド (保持する世代数: {SnapshotRing.VersionsFor(peak)}), 7900Xの{peakSpeed}倍速");
    Console.WriteLine("threads    raw/s  effective/s  success  snapshot  theory    clock");
    foreach (int n in threadCounts)
    {
        var r = CpuBenchmark.Run(n, budget / threadCounts.Length, peak, peakSpeed, emulate);
        Console.WriteLine($"{n,7} {r.RawPerSecond,8:F0} {r.EffectivePerSecond,12:F0} {r.SuccessRate,8:P1} " +
            $"{r.SnapshotRate,9:P1} {SnapshotRing.TheoreticalSuccessRate(n, peak),7:P1} {r.ClockRate,8:P1}");
    }
}

void ClockTable()
{
    const int Samples = 1_000_000;
    var rng = new Random(1);
    Console.WriteLine($"頂点: 作者のPCの{peakSpeed}倍速");
    Console.WriteLine("speed  single  multi     2D     3D   (作者のPC = 100)");
    foreach (double speed in new[] { 0.5, 0.8, 1.0, 1.05, 1.1, 1.2, 1.33, 1.5, 1.75, 2.0, 2.5, 3.0, 5.0 })
    {
        Console.WriteLine($"{speed,5:F2} {CpuScore(1, speed),7:F1} {CpuScore(logical, speed),6:F1} {Score2D(speed),6:F1} {Score3D(speed),6:F1}");
    }

    double CpuScore(int threads, double speed) =>
        Score(new CoarseClock(threads, peakSpeed).IsMeasurable, CoarseClock.BaselineSeconds(threads), speed);

    double Score2D(double speed) =>
        Score(options.CreateMonitor2D().IsShownWhole, 1 / GraphicsBenchmark.Baseline2D, speed);

    // 3Dは開始時刻に左右されないので1回で済む。作者のPCでも一部は無効になるので、それを100とする
    double Score3D(double speed) => 100 * ValidFps3D(speed) / ValidFps3D(1);

    double ValidFps3D(double speed)
    {
        long duration = (long)(System.Diagnostics.Stopwatch.Frequency / (GraphicsBenchmark.Baseline3D * speed));
        return speed * options.CreatePhysics3D().Advance(0, duration);
    }

    // 開始時刻をばらつかせて、有効になる割合を数える
    double Score(Func<long, long, bool> isValid, double baselineSeconds, double speed)
    {
        long duration = (long)(System.Diagnostics.Stopwatch.Frequency * baselineSeconds / speed);
        int valid = 0;
        for (int i = 0; i < Samples; i++)
        {
            long start = rng.NextInt64(1L << 40);
            if (isValid(start, start + duration)) valid++;
        }
        return 100 * speed * valid / Samples;
    }
}

bool SaveShot(bool is3D)
{
    try
    {
        using var gpu = new GpuDevice();
        if (is3D)
        {
            var physics = options.CreatePhysics3D();
            using var scene = new Scene3D(gpu, physics);
            long frameTime = (long)(System.Diagnostics.Stopwatch.Frequency / GraphicsBenchmark.Baseline3D);
            physics.Advance(0, frameTime);
            scene.Draw(0);
            scene.Save(shotPath);
        }
        else
        {
            using var scene = new Scene2D(gpu);
            scene.Draw(60);
            scene.Save(shotPath);
        }
        Console.WriteLine($"保存しました: {Path.GetFullPath(shotPath)} ({gpu.Name})");
        return true;
    }
    catch (Exception e)
    {
        Console.Error.WriteLine($"保存できませんでした ({e.Message})");
        return false;
    }
}
