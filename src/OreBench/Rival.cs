using System.Diagnostics;

namespace OreBench
{
	/// <summary>
	/// ランキングに並べる比較用の構成。
	/// 実測ではなく、公開ベンチマークから見積もった作者のPCとの速さの比に、このベンチマークの理論値を当てはめて点数を出す。
	/// </summary>
	/// <param name="Single">CPU 1スレッドの速さの比。2DはCPUで頭打ちになると想定し、同じ値を使う。</param>
	/// <param name="Multi">CPU 全スレッドの速さの比</param>
	/// <param name="Graphics3D">3D描画の速さの比</param>
	internal sealed record Rival(
		string Cpu,
		string Gpu,
		int Threads,
		double Single,
		double Multi,
		double Graphics3D)
	{
		/// <summary>作者のPCより上位の4台と、下位の2台</summary>
		public static readonly IReadOnlyList<Rival> All =
		[
			new("Threadripper PRO 9995WX", "GeForce RTX 5090", 192, 1.05, 6, 5.5),
			new("Core Ultra 9 285K", "GeForce RTX 5080", 24, 1.19, 1.47, 3.6),
			new("Ryzen 9 9950X3D", "Radeon RX 9070 XT", 32, 1.12, 1.46, 3.3),
			new("Core i9-14900K", "Radeon RX 7900 XTX", 32, 1.16, 1.35, 3.3),
			new("Core i5-12400", "GeForce RTX 3050", 12, 0.82, 0.43, 0.78),
			new("Ryzen 5 3600", "GeForce GTX 1660 SUPER", 12, 0.61, 0.33, 0.75)
		];

		/// <summary>総合スコアの推定値</summary>
		public BenchmarkTotal Estimate(BenchmarkOptions options)
		{
			var score = 0.0;
			var unlockedScore = 0.0;
			foreach (var kind in BenchmarkSuite.Kinds)
			{
				var (valid, raw) = Estimate(kind, options);
				var points = BenchmarkSuite.GetPointsPerUnit(kind);
				score += valid * points;
				unlockedScore += raw * points;
			}
			return new BenchmarkTotal(score, unlockedScore);
		}

		private (double Valid, double Raw) Estimate(BenchmarkKind kind, BenchmarkOptions options)
		{
			switch (kind)
			{
			case BenchmarkKind.CpuSingle:
				return Limit(CoarseClock.SingleBaseline * Single, GetTwoTickRate(Single, options));

			case BenchmarkKind.CpuMulti:
				var snapshotRate = SnapshotRing.TheoreticalSuccessRate(Threads, options.PeakThreads);
				return Limit(CoarseClock.MultiBaseline * Multi, GetTwoTickRate(Multi, options) * snapshotRate);

			case BenchmarkKind.Graphics2D:
				return Limit(GraphicsBenchmark.Baseline2D * Single, GetTwoTickRate(Single, options));

			case BenchmarkKind.Graphics3D:
				var fps = GraphicsBenchmark.Baseline3D * Graphics3D;
				return Limit(fps, options.CreatePhysics3D().Advance(0, (long)(Stopwatch.Frequency / fps)));

			default:
				throw new ArgumentOutOfRangeException(nameof(kind));
			}
		}

		private static (double Valid, double Raw) Limit(double raw, double validRate)
		{
			return (raw * validRate, raw);
		}

		/// <summary><see cref="CoarseClock"/> と <see cref="VirtualMonitor"/> に共通の、有効になる確率の理論値</summary>
		private static double GetTwoTickRate(double speed, BenchmarkOptions options)
		{
			return Math.Clamp(2 * options.PeakSpeed / speed - 1, 0, 1);
		}
	}
}
