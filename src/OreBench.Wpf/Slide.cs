using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OreBench.Wpf
{
	/// <summary>
	/// 値が変わると、その位置や長さまで滑らかに動かす添付プロパティ。
	/// 測定に影響するので、測定中に変わる値には使わない。
	/// </summary>
	public static class Slide
	{
		public static readonly DependencyProperty OffsetYProperty = DependencyProperty.RegisterAttached(
			"OffsetY",
			typeof(double),
			typeof(Slide),
			new PropertyMetadata(0.0, OnOffsetYChanged));

		public static readonly DependencyProperty ScaleXProperty = DependencyProperty.RegisterAttached(
			"ScaleX",
			typeof(double),
			typeof(Slide),
			new PropertyMetadata(1.0, OnScaleXChanged));

		private static readonly Duration Duration = TimeSpan.FromSeconds(1.2);

		public static double GetOffsetY(DependencyObject element) => (double)element.GetValue(OffsetYProperty);
		public static void SetOffsetY(DependencyObject element, double value) => element.SetValue(OffsetYProperty, value);
		public static double GetScaleX(DependencyObject element) => (double)element.GetValue(ScaleXProperty);
		public static void SetScaleX(DependencyObject element, double value) => element.SetValue(ScaleXProperty, value);

		private static void OnOffsetYChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var element = (UIElement)d;
			if (element.RenderTransform is not TranslateTransform transform || transform.IsFrozen)
			{
				transform = new TranslateTransform();
				element.RenderTransform = transform;
			}
			Move(element, transform, TranslateTransform.YProperty, (double)e.NewValue);
		}

		private static void OnScaleXChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var element = (UIElement)d;
			if (element.RenderTransform is not ScaleTransform transform || transform.IsFrozen)
			{
				transform = new ScaleTransform();
				element.RenderTransform = transform;
			}
			Move(element, transform, ScaleTransform.ScaleXProperty, (double)e.NewValue);
		}

		private static void Move(UIElement element, Animatable transform, DependencyProperty property, double value)
		{
			if (!element.IsVisible)
			{
				transform.BeginAnimation(property, null);
				transform.SetValue(property, value);
				return;
			}

			transform.BeginAnimation(property, new DoubleAnimation(value, Duration)
			{
				EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
			});
		}
	}
}
