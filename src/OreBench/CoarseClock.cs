using System.Diagnostics;

namespace OreBench
{
	/// <summary>
	/// 目盛りの粗い時計。計算1回の所要時間をこれで測り、2目盛り未満なら誤差が大きすぎるので無効とする。
	///
	/// 所要時間を d、目盛りの幅を T とすると、有効になる確率は d が 2T 以上で1、T 以下で0、その間は d/T - 1。
	/// 有効な計算の数は d = 2T で最大になり、そこから速くなるほど減って、2倍速で0になる。
	///
	/// 目盛りの幅はスレッド数に比例させる(1つの更新係が、各スレッドの時計を順番に進めるイメージ)。
	/// こうすると1スレッドの速さではなく全体の処理量で効くので、コア数の少ないCPUが巻き添えにならない。
	/// </summary>
	internal sealed class CoarseClock
	{
		public const double DefaultPeakSpeed = 1.05;
		public const double MinPeakSpeed = 0.1;
		public const double MaxPeakSpeed = 100;

		// 7900X の1秒あたりの計算回数。2026-12-28 の通常測定(--long)の総数
		public const double SingleBaseline = 14827;
		public const double MultiBaseline = 165878;

		private const int MinTicks = 2;

		private readonly double _tick;

		/// <param name="threads">同時に走るスレッド数。1のときはシングル用の基準を使う。</param>
		/// <param name="peakSpeed">スコアの頂点にする速さ。7900X を1とする。</param>
		public CoarseClock(int threads, double peakSpeed)
		{
			_tick = Stopwatch.Frequency * BaselineSeconds(threads) / (MinTicks * peakSpeed);
		}

		/// <summary>7900X 並みの処理量のときの、計算1回の所要時間(秒)</summary>
		public static double BaselineSeconds(int threads)
		{
			return threads == 1 ? 1 / SingleBaseline : threads / MultiBaseline;
		}

		/// <param name="start"><see cref="Stopwatch.GetTimestamp"/> の値</param>
		/// <param name="end"><see cref="Stopwatch.GetTimestamp"/> の値</param>
		public bool IsMeasurable(long start, long end)
		{
			return Read(end) - Read(start) >= MinTicks;
		}

		private long Read(long timestamp)
		{
			return (long)(timestamp / _tick);
		}
	}
}
