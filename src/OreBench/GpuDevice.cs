using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace OreBench
{
	/// <summary>描画に使う Direct3D 11 デバイス。GPUが複数あるときは、高性能な方(ふつうは外付けGPU)を選ぶ。</summary>
	internal sealed class GpuDevice : IDisposable
	{
		private readonly ID3D11Query _frameEnd;

		public GpuDevice()
		{
			using var adapter = SelectAdapter();
			Name = adapter.Description1.Description;

			// アダプターを指定するときは DriverType.Unknown にする決まり
			D3D11.D3D11CreateDevice(
				adapter,
				DriverType.Unknown,
				DeviceCreationFlags.BgraSupport,
				[FeatureLevel.Level_11_0],
				out ID3D11Device? device,
				out ID3D11DeviceContext? context).CheckError();
			Device = device!;
			Context = context!;
			_frameEnd = Device.CreateQuery(QueryType.Event, QueryFlags.None);
		}

		public string Name { get; }
		public ID3D11Device Device { get; }
		public ID3D11DeviceContext Context { get; }

		/// <summary>描画に使うGPUの名前。デバイスは作らない。</summary>
		public static string GetName()
		{
			using var adapter = SelectAdapter();
			return adapter.Description1.Description;
		}

		/// <summary>送った描画命令をGPUが全部終えるまで待つ</summary>
		public void WaitForGpu()
		{
			Context.End(_frameEnd);
			Context.Flush();
			while (!Context.IsDataAvailable(_frameEnd))
			{
				Thread.SpinWait(20);
			}
		}

		/// <summary>32ビット(BGRA)のテクスチャの中身を取り出す</summary>
		/// <param name="shrink">縦横を何分の1に縮小するか。範囲内の画素を平均する。</param>
		public FrameImage Capture(ID3D11Texture2D texture, int shrink)
		{
			var width = (int)texture.Description.Width;
			var height = (int)texture.Description.Height;
			using var staging = Device.CreateTexture2D(new Texture2DDescription(
				Format.B8G8R8A8_UNorm,
				(uint)width,
				(uint)height,
				1,
				1,
				BindFlags.None,
				ResourceUsage.Staging,
				CpuAccessFlags.Read));
			Context.CopyResource(staging, texture);
			var mapped = Context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
			try
			{
				var row = new byte[width * 4];
				var outputWidth = width / shrink;
				var outputHeight = height / shrink;
				var pixels = new byte[outputWidth * outputHeight * 4];
				var sums = new int[outputWidth * 4];
				for (var y = 0; y < outputHeight * shrink; y++)
				{
					Marshal.Copy(mapped.DataPointer + y * (nint)mapped.RowPitch, row, 0, row.Length);
					for (var x = 0; x < outputWidth * shrink * 4; x++)
					{
						sums[x / 4 / shrink * 4 + x % 4] += row[x];
					}
					if (y % shrink != shrink - 1) continue;

					var output = y / shrink * outputWidth * 4;
					for (var i = 0; i < sums.Length; i++)
					{
						pixels[output + i] = (byte)(sums[i] / (shrink * shrink));
					}
					Array.Clear(sums);
				}
				return new FrameImage(pixels, outputWidth, outputHeight);
			}
			finally
			{
				Context.Unmap(staging, 0);
			}
		}

		public void Dispose()
		{
			_frameEnd.Dispose();
			Context.Dispose();
			Device.Dispose();
		}

		private static IDXGIAdapter1 SelectAdapter()
		{
			using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory6>();
			return factory.EnumAdapterByGpuPreference<IDXGIAdapter1>(0, GpuPreference.HighPerformance);
		}
	}
}
