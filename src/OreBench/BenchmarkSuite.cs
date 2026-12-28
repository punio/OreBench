using System.Diagnostics;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace OreBench
{
	internal enum BenchmarkKind
	{
		CpuSingle,
		CpuMulti,
		Graphics2D,
		Graphics3D
	}

	/// <param name="Valid">1秒あたりの有効な計算・フレームの数</param>
	/// <param name="Raw">無効分も含む、1秒あたりの計算・フレームの数</param>
	/// <param name="Score">有効な数から出した点数</param>
	/// <param name="UnlockedScore">
	/// リミッターを解除したときの点数。リミッターは合否を判定するだけで計算や描画の量を変えないので、
	/// 頂点を極端に高くして測り直さなくても、総数から出せる。
	/// </param>
	/// <param name="Error">測定できなかった理由。測定できたら null で、そうでなければ他の値は0になる。</param>
	internal sealed record BenchmarkResult(
		double Valid,
		double Raw,
		double Score,
		double UnlockedScore,
		string Unit,
		string Note,
		string? Error)
	{
		public double SuccessRate => Raw == 0 ? 0 : Valid / Raw;
	}

	/// <summary>総合スコア。各項目の合計。</summary>
	internal sealed record BenchmarkTotal(double Score, double UnlockedScore);

	/// <summary>全項目の測定。各項目を <see cref="RunsPerItem"/> 回測り、有効な数が中央値の回を採用する。</summary>
	internal sealed class BenchmarkSuite
	{
		public const int RunsPerItem = 5;

		private static readonly TimeSpan PreviewInterval = TimeSpan.FromSeconds(1);

		public static readonly IReadOnlyList<BenchmarkKind> Kinds = Enum.GetValues<BenchmarkKind>();

		private readonly BenchmarkOptions _options;
		private readonly TimeSpan _runTime;
		private readonly Subject<Unit> _runFinished = new();
		private readonly Subject<FrameImage> _previewReady = new();

		public BenchmarkSuite(BenchmarkOptions options)
		{
			_options = options;
			_runTime = options.Budget / Kinds.Count / RunsPerItem;
		}

		/// <summary>1回分の測定が終わるたびに、測定したスレッドで通知する</summary>
		public IObservable<Unit> RunFinished => _runFinished.AsObservable();

		/// <summary>
		/// 描画の測定中に約1秒ごと、最後にもう1回、縮小した絵を測定したスレッドで通知する。
		/// 取り出しにかかった時間は測定時間から除く。購読者がいなければ取り出さない。
		/// </summary>
		public IObservable<FrameImage> PreviewReady => _previewReady.AsObservable();

		public static string GetName(BenchmarkKind kind)
		{
			return kind switch
			{
				BenchmarkKind.CpuSingle => "CPU シングル",
				BenchmarkKind.CpuMulti => "CPU マルチ",
				BenchmarkKind.Graphics2D => "2D描画",
				BenchmarkKind.Graphics3D => "3D描画",
				_ => throw new ArgumentOutOfRangeException(nameof(kind))
			};
		}

		/// <summary>測定できない項目があれば null を返す</summary>
		public static BenchmarkTotal? GetTotal(IReadOnlyCollection<BenchmarkResult> results)
		{
			if (results.Count != Kinds.Count || results.Any(r => r.Error != null)) return null;
			return new BenchmarkTotal(results.Sum(r => r.Score), results.Sum(r => r.UnlockedScore));
		}

		/// <summary>1項目を測る。中断は1回分の測定の区切りで効く。</summary>
		public BenchmarkResult Measure(BenchmarkKind kind, CancellationToken token)
		{
			try
			{
				return kind switch
				{
					BenchmarkKind.CpuSingle => MeasureCpu(kind, 1, token),
					BenchmarkKind.CpuMulti => MeasureCpu(kind, Environment.ProcessorCount, token),
					BenchmarkKind.Graphics2D => Measure2D(token),
					BenchmarkKind.Graphics3D => Measure3D(token),
					_ => throw new ArgumentOutOfRangeException(nameof(kind))
				};
			}
			catch (Exception e) when (e is not OperationCanceledException)
			{
				// 描画が動かない環境でも、ほかの項目の結果は残す
				return new BenchmarkResult(0, 0, 0, 0, "", "", e.Message);
			}
		}

		private BenchmarkResult MeasureCpu(BenchmarkKind kind, int threads, CancellationToken token)
		{
			var r = RunMedian(
				() => CpuBenchmark.Run(threads, _runTime, _options.PeakThreads, _options.PeakSpeed),
				r => r.EffectivePerSecond,
				token);
			return CreateResult(
				kind,
				r.EffectivePerSecond,
				r.RawPerSecond,
				"回/秒",
				$"{threads}スレッド, 古すぎ {1 - r.SnapshotRate:P1}, 速すぎ {1 - r.ClockRate:P1}");
		}

		private BenchmarkResult Measure2D(CancellationToken token)
		{
			using var gpu = new GpuDevice();
			using var scene = new Scene2D(gpu);
			var monitor = _options.CreateMonitor2D();
			var preview = CreatePreview(scene.Capture);
			var r = RunMedian(
				() => GraphicsBenchmark.Run(
					scene.Draw,
					(shown, replaced) => monitor.IsShownWhole(shown, replaced) ? 1 : 0,
					_runTime,
					preview),
				r => r.ValidFps,
				token);
			if (_previewReady.HasObservers) _previewReady.OnNext(scene.Capture());
			return CreateResult(
				BenchmarkKind.Graphics2D,
				r.ValidFps,
				r.RawFps,
				"fps",
				$"仮想モニター {monitor.RefreshRate:F0}Hz, {gpu.Name}");
		}

		private BenchmarkResult Measure3D(CancellationToken token)
		{
			using var gpu = new GpuDevice();
			var physics = _options.CreatePhysics3D();
			using var scene = new Scene3D(gpu, physics);
			var preview = CreatePreview(scene.Capture);
			var r = RunMedian(
				() => GraphicsBenchmark.Run(scene.Draw, physics.Advance, _runTime, preview),
				r => r.ValidFps,
				token);
			if (_previewReady.HasObservers) _previewReady.OnNext(scene.Capture());
			return CreateResult(
				BenchmarkKind.Graphics3D,
				r.ValidFps,
				r.RawFps,
				"fps",
				$"止まった物体 {1 - r.SuccessRate:P1}, {gpu.Name}");
		}

		private static BenchmarkResult CreateResult(
			BenchmarkKind kind,
			double valid,
			double raw,
			string unit,
			string note)
		{
			var points = GetPointsPerUnit(kind);
			return new BenchmarkResult(
				valid,
				raw,
				valid * points,
				raw * points,
				unit,
				note,
				null);
		}

		private Func<bool> CreatePreview(Func<FrameImage> capture)
		{
			var lastTime = 0L;
			return () =>
			{
				if (!_previewReady.HasObservers) return false;
				if (Stopwatch.GetElapsedTime(lastTime) < PreviewInterval) return false;
				_previewReady.OnNext(capture());
				lastTime = Stopwatch.GetTimestamp();
				return true;
			};
		}

		private T RunMedian<T>(Func<T> run, Func<T, double> getValid, CancellationToken token)
		{
			var results = new List<T>();
			for (var i = 0; i < RunsPerItem; i++)
			{
				token.ThrowIfCancellationRequested();
				results.Add(run());
				_runFinished.OnNext(Unit.Default);
			}
			return results.OrderBy(getValid).ElementAt(RunsPerItem / 2);
		}

		/// <summary>毎秒1回(1フレーム)あたりの点数。上限はなく、世のベンチマークに近い桁になるように決めただけの値。</summary>
		public static double GetPointsPerUnit(BenchmarkKind kind)
		{
			return kind switch
			{
				BenchmarkKind.CpuSingle or BenchmarkKind.CpuMulti => 0.2,
				BenchmarkKind.Graphics2D => 400,
				BenchmarkKind.Graphics3D => 200,
				_ => throw new ArgumentOutOfRangeException(nameof(kind))
			};
		}
	}
}
