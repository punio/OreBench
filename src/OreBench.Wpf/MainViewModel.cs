using System.ComponentModel;
using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Reactive.Bindings;
using Reactive.Bindings.Extensions;

namespace OreBench.Wpf
{
	internal sealed class MainViewModel : INotifyPropertyChanged, IDisposable
	{
		private readonly TimeSpan _normalBudget;
		private readonly CompositeDisposable _disposables = [];
		private readonly RankingRowViewModel _ownRow;
		private CancellationTokenSource? _cancellation;
		private BenchmarkTotal? _total;

		/// <param name="normalBudget">全項目を合わせた既定の測定時間。「じっくり測る」ときはこの2倍になる。</param>
		public MainViewModel(TimeSpan normalBudget)
		{
			_normalBudget = normalBudget;
			var cpuName = GetCpuName();
			var gpuName = GetGpuName();
			_ownRow = new RankingRowViewModel(Shorten(cpuName), Shorten(gpuName), true);
			RankingRows = [_ownRow, .. Rival.All.Select(x => new RankingRowViewModel(x.Cpu, x.Gpu, false))];
			ComputerName = $"{cpuName} ({Environment.ProcessorCount}スレッド)  /  {gpuName}";

			PeakThreads = new ReactiveProperty<string>($"{SnapshotRing.DefaultPeakThreads}")
				.SetValidateNotifyError(x => ParsePeakThreads(x) == null ? $"1~{SnapshotRing.MaxPeakThreads}の整数を入れてください" : null)
				.AddTo(_disposables);
			PeakSpeed = new ReactiveProperty<string>(CoarseClock.DefaultPeakSpeed.ToString(CultureInfo.InvariantCulture))
				.SetValidateNotifyError(x => ParsePeakSpeed(x) == null
					? $"{CoarseClock.MinPeakSpeed}~{CoarseClock.MaxPeakSpeed}の数を入れてください"
					: null)
				.AddTo(_disposables);
			IsIdle = IsRunning.Select(x => !x).ToReadOnlyReactivePropertySlim().AddTo(_disposables);

			StartCommand = PeakThreads.ObserveHasErrors
				.CombineLatest(PeakSpeed.ObserveHasErrors, (a, b) => !a && !b)
				.ToAsyncReactiveCommand()
				.WithSubscribe(Start)
				.AddTo(_disposables);
			ToggleLimiterCommand = HasResult
				.ToReactiveCommand()
				.WithSubscribe(() => IsUnlocked.Value = !IsUnlocked.Value)
				.AddTo(_disposables);
			IsUnlocked.Subscribe(_ => UpdateScores()).AddTo(_disposables);
			CancelCommand = IsRunning
				.ToReactiveCommand()
				.WithSubscribe(Cancel)
				.AddTo(_disposables);
		}

		// 値は変わらないが、実装しておかないと WPF のバインディングがメモリリークする
		public event PropertyChangedEventHandler? PropertyChanged
		{
			add { }
			remove { }
		}

		public string ComputerName { get; }
		public IReadOnlyList<ItemViewModel> Items { get; } = BenchmarkSuite.Kinds.Select(x => new ItemViewModel(x)).ToList();
		public IEnumerable<ItemViewModel> CpuItems => Items.Where(x => x.Kind is BenchmarkKind.CpuSingle or BenchmarkKind.CpuMulti);
		public IEnumerable<ItemViewModel> GraphicsItems => Items.Where(x => x.Kind is BenchmarkKind.Graphics2D or BenchmarkKind.Graphics3D);
		public ReactiveProperty<bool> IsLong { get; } = new(false);
		public ReactiveProperty<string> PeakThreads { get; }
		public ReactiveProperty<string> PeakSpeed { get; }
		public ReactiveProperty<bool> IsRunning { get; } = new(false);
		public ReadOnlyReactivePropertySlim<bool> IsIdle { get; }

		/// <summary>全項目の測定が終わっていて、比較を出せるか</summary>
		public ReactiveProperty<bool> HasResult { get; } = new(false);

		/// <summary>リミッターを解除した点数を表示しているか</summary>
		public ReactiveProperty<bool> IsUnlocked { get; } = new(false);

		public ReactiveProperty<string> TotalScore { get; } = new("—");
		public ReactiveProperty<string> TotalCaption { get; } = new("");

		/// <summary>自分とライバルの行。この並びは固定で、順位は各行の位置で表す。</summary>
		public IReadOnlyList<RankingRowViewModel> RankingRows { get; }
		public ReactiveProperty<string> Status { get; } = new("測定中は他のアプリを閉じて、PCを触らないでください。");
		public ReactiveProperty<int> Progress { get; } = new(0);
		public int ProgressMaximum { get; } = BenchmarkSuite.Kinds.Count * BenchmarkSuite.RunsPerItem;
		public AsyncReactiveCommand StartCommand { get; }
		public ReactiveCommand CancelCommand { get; }
		public ReactiveCommand ToggleLimiterCommand { get; }

		public void Dispose()
		{
			Cancel();
			_disposables.Dispose();
		}

		private async Task Start()
		{
			if (ParsePeakThreads(PeakThreads.Value) is not { } peakThreads) return;
			if (ParsePeakSpeed(PeakSpeed.Value) is not { } peakSpeed) return;

			using var cancellation = new CancellationTokenSource();
			_cancellation = cancellation;
			IsRunning.Value = true;
			Progress.Value = 0;
			_total = null;
			HasResult.Value = false;
			IsUnlocked.Value = false;
			UpdateScores();
			foreach (var item in Items)
			{
				item.Reset();
			}

			var budget = IsLong.Value ? _normalBudget * 2 : _normalBudget;
			var options = new BenchmarkOptions(budget, peakThreads, peakSpeed);
			var suite = new BenchmarkSuite(options);
			using var subscription = suite.RunFinished.Subscribe(_ => Progress.Value++);
			try
			{
				var results = new List<BenchmarkResult>();
				foreach (var item in Items)
				{
					results.Add(await Measure(suite, item, cancellation.Token));
				}

				_total = BenchmarkSuite.GetTotal(results);
				if (_total != null) SetRanking(_total, options);
				HasResult.Value = _total != null;
				UpdateScores();
				Status.Value = _total != null ? "測定が終わりました。" : "測定できなかった項目があるため、総合スコアは出せません。";
			}
			catch (OperationCanceledException)
			{
				Status.Value = "中断しました。";
			}
			finally
			{
				_cancellation = null;
				IsRunning.Value = false;
			}
		}

		private async Task<BenchmarkResult> Measure(BenchmarkSuite suite, ItemViewModel item, CancellationToken token)
		{
			Status.Value = $"{item.Name}を測定しています。PCを触らないでください。";
			item.Detail.Value = "測定中";
			item.IsMeasuring.Value = true;
			try
			{
				using var subscription = suite.PreviewReady.Subscribe(item.ShowPreview);
				var result = await Task.Run(() => suite.Measure(item.Kind, token), token);
				item.Show(result, IsUnlocked.Value);
				return result;
			}
			catch (OperationCanceledException)
			{
				item.Reset();
				throw;
			}
			finally
			{
				item.IsMeasuring.Value = false;
			}
		}

		private void SetRanking(BenchmarkTotal ownTotal, BenchmarkOptions options)
		{
			foreach (var (row, rival) in RankingRows.Where(x => !x.IsOwn).Zip(Rival.All))
			{
				row.Total = rival.Estimate(options);
			}
			_ownRow.Total = ownTotal;
		}

		private void UpdateScores()
		{
			TotalCaption.Value = IsUnlocked.Value ? "総合スコア (リミッター解除)" : "総合スコア";
			foreach (var item in Items)
			{
				item.UpdateScore(IsUnlocked.Value);
			}

			if (_total == null)
			{
				TotalScore.Value = "—";
				return;
			}

			TotalScore.Value = $"{(IsUnlocked.Value ? _total.UnlockedScore : _total.Score):N0}";

			var ranking = RankingRows.OrderByDescending(x => x.GetScore(IsUnlocked.Value)).ToList();
			var topScore = Math.Max(ranking[0].GetScore(IsUnlocked.Value), 1);
			for (var i = 0; i < ranking.Count; i++)
			{
				var row = ranking[i];
				var score = row.GetScore(IsUnlocked.Value);
				row.Rank.Value = i + 1;
				row.Score.Value = $"{score:N0}";
				row.Offset.Value = i * RankingRowViewModel.Height;
				row.Bar.Value = score / topScore;
			}
		}

		private void Cancel()
		{
			if (_cancellation == null) return;
			Status.Value = "中断しています。";
			_cancellation.Cancel();
		}

		private static int? ParsePeakThreads(string? text)
		{
			if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
			return value is >= 1 and <= SnapshotRing.MaxPeakThreads ? value : null;
		}

		private static double? ParsePeakSpeed(string? text)
		{
			if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
			return value is >= CoarseClock.MinPeakSpeed and <= CoarseClock.MaxPeakSpeed ? value : null;
		}

		/// <summary>ランキングに収まるよう、名前からメーカー名や「12-Core Processor」などを省く</summary>
		private static string Shorten(string name)
		{
			return Regex.Replace(name, @"\((R|TM)\)|^(AMD|Intel|NVIDIA)(\(R\))?\s+|\s+(\d+-Core\s+)?Processor$|\s+CPU\b.*$", "").Trim();
		}

		private static string GetGpuName()
		{
			try
			{
				return GpuDevice.GetName();
			}
			catch (Exception)
			{
				// 描画が動かない環境でも、画面は出してCPUだけは測れるようにする
				return "不明なGPU";
			}
		}

		private static string GetCpuName()
		{
			var name = Registry.GetValue(
				@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
				"ProcessorNameString",
				null) as string;
			return name?.Trim() ?? "不明なCPU";
		}
	}
}
