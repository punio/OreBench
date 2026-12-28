namespace OreBench
{
	/// <param name="Budget">全項目を合わせた測定時間</param>
	/// <param name="PeakThreads">スコアの頂点にするスレッド数。<see cref="SnapshotRing"/> を参照。</param>
	/// <param name="PeakSpeed">スコアの頂点にする速さ。作者のPCを1とする。</param>
	internal sealed record BenchmarkOptions(TimeSpan Budget, int PeakThreads, double PeakSpeed)
	{
		public VirtualMonitor CreateMonitor2D()
		{
			return new VirtualMonitor(GraphicsBenchmark.Baseline2D * PeakSpeed);
		}

		public ClunkyPhysics CreatePhysics3D()
		{
			return new ClunkyPhysics(GraphicsBenchmark.Baseline3D * PeakSpeed);
		}
	}
}
