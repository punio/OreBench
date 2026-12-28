using System.ComponentModel;
using Reactive.Bindings;

namespace OreBench.Wpf
{
	/// <summary>ランキングの1行。並び順は変えず、順位に応じた位置まで行を動かす。</summary>
	internal sealed class RankingRowViewModel : INotifyPropertyChanged
	{
		/// <summary>1行の高さ。MainWindow.xaml でも参照する。</summary>
		public const double Height = 64;

		public RankingRowViewModel(string cpu, string gpu, bool isOwn)
		{
			Cpu = cpu;
			Gpu = gpu;
			IsOwn = isOwn;
		}

		// 値は変わらないが、実装しておかないと WPF のバインディングがメモリリークする
		public event PropertyChangedEventHandler? PropertyChanged
		{
			add { }
			remove { }
		}

		public string Cpu { get; }
		public string Gpu { get; }
		public bool IsOwn { get; }

		/// <summary>自分の行は、動くときに他の行の手前に出す</summary>
		public int ZIndex => IsOwn ? 1 : 0;
		public string? ToolTip => IsOwn ? null : "公開ベンチマークから見積もった推定値";
		public BenchmarkTotal? Total { get; set; }
		public ReactiveProperty<int> Rank { get; } = new(1);
		public ReactiveProperty<string> Score { get; } = new("");
		public ReactiveProperty<double> Offset { get; } = new(0);

		/// <summary>棒の長さ。1位を1とする。</summary>
		public ReactiveProperty<double> Bar { get; } = new(0);

		public double GetScore(bool isUnlocked)
		{
			if (Total == null) return 0;
			return isUnlocked ? Total.UnlockedScore : Total.Score;
		}
	}
}
