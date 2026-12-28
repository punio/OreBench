using System.Diagnostics;

namespace OreBench
{
	/// <summary>
	/// 垂直同期なしでフレームを受け取る仮想モニター。休みなく画面を上から下へ走査し続ける。
	///
	/// 走査の途中でフレームが切り替わると、画面の上下で別のフレームが映る(ティアリング)。
	/// 次のフレームが来るまでに一度も全体が映らなかったフレームは、見えなかったものとして無効にする。
	///
	/// フレームの間隔を d、1回の走査時間を T とすると、有効になる確率は d が 2T 以上で1、T 以下で0、その間は d/T - 1。
	/// 有効なフレームの数は d = 2T で最大になり、そこから速くなるほど減って、2倍速で0になる。
	/// </summary>
	internal sealed class VirtualMonitor
	{
		private readonly double _scan;

		/// <param name="peakFps">スコアの頂点にするフレームレート</param>
		public VirtualMonitor(double peakFps)
		{
			RefreshRate = peakFps * 2;
			_scan = Stopwatch.Frequency / RefreshRate;
		}

		/// <summary>走査の周波数(Hz)</summary>
		public double RefreshRate { get; }

		/// <summary>表示されていた間に、走査が最初から最後まで1回以上済んだか</summary>
		/// <param name="shown">このフレームに切り替わった時刻(<see cref="Stopwatch.GetTimestamp"/> の値)</param>
		/// <param name="replaced">次のフレームに切り替わった時刻</param>
		public bool IsShownWhole(long shown, long replaced)
		{
			var firstScan = Math.Ceiling(shown / _scan);
			return (firstScan + 1) * _scan <= replaced;
		}
	}
}
