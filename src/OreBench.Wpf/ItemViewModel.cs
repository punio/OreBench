using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Reactive.Bindings;

namespace OreBench.Wpf
{
	/// <summary>測定項目1つ分の表示</summary>
	internal sealed class ItemViewModel : INotifyPropertyChanged
	{
		private BenchmarkResult? _result;

		public ItemViewModel(BenchmarkKind kind)
		{
			Kind = kind;
			Name = BenchmarkSuite.GetName(kind);
			Reset();
		}

		// 値は変わらないが、実装しておかないと WPF のバインディングがメモリリークする
		public event PropertyChangedEventHandler? PropertyChanged
		{
			add { }
			remove { }
		}

		public BenchmarkKind Kind { get; }
		public string Name { get; }
		public ReactiveProperty<string> Score { get; } = new("");
		public ReactiveProperty<string> Detail { get; } = new("");
		public ReactiveProperty<string> Note { get; } = new("");
		public ReactiveProperty<bool> IsMeasuring { get; } = new(false);

		/// <summary>測定中のプレビュー。測定後は最後に描いた絵が残る。CPUの項目ではずっと null。</summary>
		public ReactiveProperty<ImageSource?> Image { get; } = new();

		public void Reset()
		{
			_result = null;
			Score.Value = "—";
			Detail.Value = "未測定";
			Note.Value = "";
			Image.Value = null;
			IsMeasuring.Value = false;
		}

		public void Show(BenchmarkResult result, bool isUnlocked)
		{
			if (result.Error != null)
			{
				Detail.Value = "測定できませんでした";
				Note.Value = result.Error;
				return;
			}

			_result = result;
			UpdateScore(isUnlocked);
			Detail.Value = $"有効 {result.Valid:N1} {result.Unit}  /  総数 {result.Raw:N1} {result.Unit}  ({result.SuccessRate:P1})";
			Note.Value = result.Note;
		}

		public void UpdateScore(bool isUnlocked)
		{
			if (_result == null) return;
			Score.Value = $"{(isUnlocked ? _result.UnlockedScore : _result.Score):N0}";
		}

		/// <summary>測定したスレッドから呼んでよい。画面のスレッドの手間を減らすため、画像の変換はここで済ませる。</summary>
		public void ShowPreview(FrameImage image)
		{
			var source = BitmapSource.Create(
				image.Width,
				image.Height,
				96,
				96,
				PixelFormats.Bgr32,
				null,
				image.Pixels,
				image.Width * 4);
			source.Freeze();
			Image.Value = source;
		}
	}
}
