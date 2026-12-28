using System.Diagnostics;

namespace OreBench
{
	/// <param name="Frames">描いたフレームの総数(純粋な描画性能)</param>
	/// <param name="ValidFrames">そのうち有効だった分(スコアの対象)。3Dでは1フレームの一部だけが有効になる。</param>
	internal readonly record struct GraphicsResult(int Frames, double ValidFrames, double Seconds)
	{
		public double RawFps => Frames / Seconds;
		public double ValidFps => ValidFrames / Seconds;
		public double SuccessRate => Frames == 0 ? 0 : ValidFrames / Frames;
	}

	internal static class GraphicsBenchmark
	{
		// 作者のPC(7900X + RX 6600)のフレームレート。2026-12-28 の通常測定(--long)の総描画
		public const double Baseline2D = 28.5;
		public const double Baseline3D = 67.2;

		/// <param name="draw">フレーム番号を受け取り、GPUが描き終わるまで戻らない描画処理</param>
		/// <param name="validate">フレームの開始・終了時刻を受け取り、有効な割合(0~1)を返す処理。毎フレーム1回呼ぶ。</param>
		/// <param name="total">所要時間。最初の2割はウォームアップで、集計しない。</param>
		/// <param name="preview">
		/// フレームの合間に呼ぶ処理。何かしたときは true を返す。そのときは、かかった時間を測定時間から除く。
		/// </param>
		public static GraphicsResult Run(
			Action<int> draw,
			Func<long, long, double> validate,
			TimeSpan total,
			Func<bool>? preview = null)
		{
			var frame = 0;
			RunPhase(total * 0.2);
			return RunPhase(total * 0.8);

			GraphicsResult RunPhase(TimeSpan duration)
			{
				var count = 0;
				var valid = 0.0;
				var measured = 0L;
				var shown = Stopwatch.GetTimestamp();
				while (Stopwatch.GetElapsedTime(0, measured) < duration)
				{
					// 次のフレームが描き上がった瞬間に、今のフレームは画面から消える
					draw(frame++);
					var replaced = Stopwatch.GetTimestamp();
					count++;
					valid += validate(shown, replaced);
					measured += replaced - shown;
					shown = preview?.Invoke() == true ? Stopwatch.GetTimestamp() : replaced;
				}
				return new GraphicsResult(count, valid, Stopwatch.GetElapsedTime(0, measured).TotalSeconds);
			}
		}
	}
}
