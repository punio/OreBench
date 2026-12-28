using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace OreBench
{
	/// <summary>
	/// Direct2D で描く2Dのシーン。4Kのオフスクリーンに、グラデーション・半透明の図形・曲線・文字を描く。
	/// 絵はフレーム番号だけで決まるので、どの環境でも描く量は同じになる。
	/// </summary>
	internal sealed class Scene2D : IDisposable
	{
		public const int Width = 3840;
		public const int Height = 2160;

		private const int EllipseCount = 1500;
		private const int CardCount = 500;
		private const int CurveCount = 200;
		private const int TextCount = 200;

		private readonly GpuDevice _gpu;
		private readonly ID3D11Texture2D _texture;
		private readonly ID2D1Factory1 _factory;
		private readonly ID2D1Device _device;
		private readonly ID2D1DeviceContext _context;
		private readonly ID2D1Bitmap1 _target;
		private readonly ID2D1SolidColorBrush _brush;
		private readonly ID2D1GradientStopCollection _stops;
		private readonly ID2D1LinearGradientBrush _background;
		private readonly ID2D1PathGeometry _curve;
		private readonly IDWriteFactory _writeFactory;
		private readonly IDWriteTextFormat _textFormat;
		private readonly Item[] _items;

		public Scene2D(GpuDevice gpu)
		{
			_gpu = gpu;
			_texture = gpu.Device.CreateTexture2D(new Texture2DDescription(
				Format.B8G8R8A8_UNorm,
				Width,
				Height,
				1,
				1,
				BindFlags.RenderTarget | BindFlags.ShaderResource));

			_factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(Vortice.Direct2D1.FactoryType.SingleThreaded, DebugLevel.None);
			using (var dxgiDevice = gpu.Device.QueryInterface<IDXGIDevice>())
			{
				_device = _factory.CreateDevice(dxgiDevice);
			}
			_context = _device.CreateDeviceContext(DeviceContextOptions.None);
			using (var surface = _texture.QueryInterface<IDXGISurface>())
			{
				var format = new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
				_target = _context.CreateBitmapFromDxgiSurface(
					surface,
					new BitmapProperties1(format, 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
			}
			_context.Target = _target;

			_brush = _context.CreateSolidColorBrush(new Color4(1, 1, 1, 1), null);
			_stops = _context.CreateGradientStopCollection(
			[
				new GradientStop(0, new Color4(0.05f, 0.08f, 0.20f, 1)),
				new GradientStop(1, new Color4(0.30f, 0.10f, 0.35f, 1))
			]);
			_background = _context.CreateLinearGradientBrush(
				new LinearGradientBrushProperties(Vector2.Zero, new Vector2(Width, Height)),
				_stops);
			_curve = CreateCurve();

			_writeFactory = DWrite.DWriteCreateFactory<IDWriteFactory>(Vortice.DirectWrite.FactoryType.Shared);
			_textFormat = _writeFactory.CreateTextFormat("Segoe UI", 32);

			var rng = new Random(1);
			_items = Enumerable.Range(0, EllipseCount + CardCount + CurveCount + TextCount)
				.Select(_ => new Item(rng))
				.ToArray();
		}

		/// <summary>1フレーム描き、GPUが描き終わるまで待つ</summary>
		public void Draw(int frame)
		{
			_context.BeginDraw();
			_context.Transform = Matrix3x2.Identity;
			_context.FillRectangle(new Rect(0, 0, Width, Height), _background);

			var items = _items.AsSpan();
			foreach (var item in items[..EllipseCount])
			{
				_brush.Color = item.Color;
				_context.FillEllipse(new Ellipse(item.Position(frame), item.Size, item.Size * 0.7f), _brush);
			}
			items = items[EllipseCount..];

			foreach (var item in items[..CardCount])
			{
				_brush.Color = item.Color;
				_context.Transform = item.Transform(frame);
				var card = new RoundedRectangle(new System.Drawing.RectangleF(-item.Size, -item.Size, item.Size * 2, item.Size * 2), 12, 12);
				_context.FillRoundedRectangle(card, _brush);
				_context.DrawRoundedRectangle(card, _brush, 3);
			}
			items = items[CardCount..];

			foreach (var item in items[..CurveCount])
			{
				_brush.Color = item.Color;
				_context.Transform = item.Transform(frame);
				_context.DrawGeometry(_curve, _brush, 4);
			}
			items = items[CurveCount..];

			_context.Transform = Matrix3x2.Identity;
			foreach (var item in items)
			{
				_brush.Color = new Color4(item.Color.R, item.Color.G, item.Color.B, 1);
				var position = item.Position(frame);
				_context.DrawText("OreBench 2D 俺のPC", _textFormat, new Rect(position.X, position.Y, 400, 50), _brush);
			}

			_context.EndDraw().CheckError();
			_gpu.WaitForGpu();
		}

		/// <summary>最後に描いた絵を、縦横1/4に縮小して取り出す</summary>
		public FrameImage Capture()
		{
			return _gpu.Capture(_texture, 4);
		}

		/// <summary>最後に描いた絵をBMPで保存する</summary>
		public void Save(string path)
		{
			_gpu.Capture(_texture, 1).SaveBmp(path);
		}

		public void Dispose()
		{
			_textFormat.Dispose();
			_writeFactory.Dispose();
			_curve.Dispose();
			_background.Dispose();
			_stops.Dispose();
			_brush.Dispose();
			_context.Target = null;
			_target.Dispose();
			_context.Dispose();
			_device.Dispose();
			_factory.Dispose();
			_texture.Dispose();
		}

		private ID2D1PathGeometry CreateCurve()
		{
			ID2D1PathGeometry curve = _factory.CreatePathGeometry();
			using var sink = curve.Open();
			sink.BeginFigure(new Vector2(-300, 0), FigureBegin.Hollow);
			for (var i = 0; i < 6; i++)
			{
				var x = -300 + i * 100;
				var y = i % 2 == 0 ? 150 : -150;
				sink.AddBezier(new BezierSegment
				{
					Point1 = new Vector2(x + 30, y),
					Point2 = new Vector2(x + 70, y),
					Point3 = new Vector2(x + 100, 0)
				});
			}
			sink.EndFigure(FigureEnd.Open);
			sink.Close();
			return curve;
		}

		/// <summary>動き回る図形1つ分の設定</summary>
		private readonly struct Item
		{
			private readonly Vector2 _start;
			private readonly Vector2 _velocity;
			private readonly float _spin;

			public Item(Random rng)
			{
				_start = new Vector2(rng.NextSingle() * Width, rng.NextSingle() * Height);
				_velocity = new Vector2(rng.NextSingle() - 0.5f, rng.NextSingle() - 0.5f) * 16;
				_spin = (rng.NextSingle() - 0.5f) * 0.1f;
				Size = 20 + rng.NextSingle() * 80;
				Color = new Color4(
					0.3f + rng.NextSingle() * 0.7f,
					0.3f + rng.NextSingle() * 0.7f,
					0.3f + rng.NextSingle() * 0.7f,
					0.3f);
			}

			public float Size { get; }
			public Color4 Color { get; }

			public Vector2 Position(int frame)
			{
				return new Vector2(Wrap(_start.X + _velocity.X * frame, Width), Wrap(_start.Y + _velocity.Y * frame, Height));
			}

			public Matrix3x2 Transform(int frame)
			{
				return Matrix3x2.CreateRotation(_spin * frame) * Matrix3x2.CreateTranslation(Position(frame));
			}

			// 画面の外に出たら反対側から出す
			private static float Wrap(float value, float size)
			{
				return value - MathF.Floor(value / size) * size;
			}
		}
	}
}
