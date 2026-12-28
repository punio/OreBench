using System.Diagnostics;
using System.Numerics;

namespace OreBench
{
	/// <summary>
	/// フレームレートが高すぎると物体が止まる、出来の悪い物理演算。
	///
	/// 1フレームの移動量が <see cref="MinStep"/> に満たない物体は、移動量が0に切り捨てられて動かない。
	/// 前のフレームと同じ位置の物体は、描いていないのと同じとみなして無効にする。
	/// フレームレート f で動けるのは、速さが MinStep × f 以上の物体だけになる。
	///
	/// 物体の速さは、動ける割合が 1 / (1 + (f/f0)^3 / 2) になるように配る(f0 は頂点にするフレームレート)。
	/// 有効な描画の数 f / (1 + (f/f0)^3 / 2) は f = f0 で最大になり、そこから速くなるほど減るが、0にはならない。
	/// </summary>
	internal sealed class ClunkyPhysics
	{
		public const int Count = 4096;

		/// <summary>1フレームで動ける最小の距離</summary>
		public const float MinStep = 0.02f;

		/// <summary>物体が動き回る範囲。中心は原点で、外に出たら反対側から出す。</summary>
		public static readonly Vector3 Area = new(44, 26, 24);

		private readonly Vector3[] _positions = new Vector3[Count];
		private readonly Vector3[] _directions = new Vector3[Count];
		private readonly float[] _speeds = new float[Count];
		private readonly float[] _travels = new float[Count];
		private readonly bool[] _moved = new bool[Count];

		/// <param name="peakFps">スコアの頂点にするフレームレート</param>
		public ClunkyPhysics(double peakFps)
		{
			var rng = new Random(1);
			for (var i = 0; i < Count; i++)
			{
				_positions[i] = (new Vector3(rng.NextSingle(), rng.NextSingle(), rng.NextSingle()) - new Vector3(0.5f)) * Area;
				_directions[i] = Vector3.Normalize(new Vector3(
					rng.NextSingle() - 0.5f,
					rng.NextSingle() - 0.5f,
					rng.NextSingle() - 0.5f + 0.001f));

				// 乱数だと割合がぶれるので、分布を等間隔に区切って配る
				var ratio = (i + 0.5) / Count;
				_speeds[i] = (float)(MinStep * peakFps * Math.Cbrt(2 * (1 / ratio - 1)));
			}
		}

		public ReadOnlySpan<Vector3> Positions => _positions;

		/// <summary>物体ごとの移動距離の合計。回転に使う。</summary>
		public ReadOnlySpan<float> Travels => _travels;

		/// <summary>直前の <see cref="Advance"/> で動いたか</summary>
		public ReadOnlySpan<bool> Moved => _moved;

		/// <summary>1フレーム分進めて、動けた物体の割合を返す</summary>
		/// <param name="start">前のフレームの時刻(<see cref="Stopwatch.GetTimestamp"/> の値)</param>
		/// <param name="end">今のフレームの時刻</param>
		public double Advance(long start, long end)
		{
			var seconds = (float)Stopwatch.GetElapsedTime(start, end).TotalSeconds;
			var movedCount = 0;
			for (var i = 0; i < Count; i++)
			{
				var step = _speeds[i] * seconds;
				_moved[i] = step >= MinStep;
				if (!_moved[i]) continue;

				movedCount++;
				_travels[i] += step;
				_positions[i] = Wrap(_positions[i] + _directions[i] * step);
			}
			return (double)movedCount / Count;
		}

		private static Vector3 Wrap(Vector3 position)
		{
			return new Vector3(
				Wrap(position.X, Area.X),
				Wrap(position.Y, Area.Y),
				Wrap(position.Z, Area.Z));
		}

		private static float Wrap(float value, float size)
		{
			return value - MathF.Round(value / size) * size;
		}
	}
}
