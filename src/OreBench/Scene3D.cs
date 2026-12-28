using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace OreBench
{
	/// <summary>
	/// Direct3D 11 で描く3Dのシーン。4Kのオフスクリーンに、<see cref="ClunkyPhysics"/> の物体をトーラスとして描く。
	/// 止まっている物体は灰色になる。
	/// </summary>
	internal sealed class Scene3D : IDisposable
	{
		private const int Width = 3840;
		private const int Height = 2160;

		// トーラスの分割数
		private const int RingCount = 32;
		private const int SideCount = 16;

		private static readonly Vector3 Eye = new(0, 0, 34);
		private static readonly Vector3 StoppedColor = new(0.35f);

		private readonly GpuDevice _gpu;
		private readonly ClunkyPhysics _physics;
		private readonly ID3D11Texture2D _texture;
		private readonly ID3D11RenderTargetView _targetView;
		private readonly ID3D11Texture2D _depth;
		private readonly ID3D11DepthStencilView _depthView;
		private readonly ID3D11VertexShader _vertexShader;
		private readonly ID3D11PixelShader _pixelShader;
		private readonly ID3D11InputLayout _inputLayout;
		private readonly ID3D11RasterizerState _rasterizer;
		private readonly ID3D11Buffer _vertices;
		private readonly ID3D11Buffer _indices;
		private readonly ID3D11Buffer _instances;
		private readonly ID3D11Buffer _camera;
		private readonly uint _indexCount;
		private readonly Instance[] _instanceData = new Instance[ClunkyPhysics.Count];
		private readonly Vector3[] _colors = new Vector3[ClunkyPhysics.Count];
		private readonly float[] _sizes = new float[ClunkyPhysics.Count];
		private readonly float[] _angles = new float[ClunkyPhysics.Count];

		public Scene3D(GpuDevice gpu, ClunkyPhysics physics)
		{
			_gpu = gpu;
			_physics = physics;
			var device = gpu.Device;

			_texture = device.CreateTexture2D(new Texture2DDescription(
				Format.B8G8R8A8_UNorm,
				Width,
				Height,
				1,
				1,
				BindFlags.RenderTarget));
			_targetView = device.CreateRenderTargetView(_texture, null);
			_depth = device.CreateTexture2D(new Texture2DDescription(
				Format.D32_Float,
				Width,
				Height,
				1,
				1,
				BindFlags.DepthStencil));
			_depthView = device.CreateDepthStencilView(_depth, null);

			var source = LoadShaderSource();
			using var vertexCode = CompileShader(source, "VertexMain", "vs_5_0");
			using var pixelCode = CompileShader(source, "PixelMain", "ps_5_0");
			_vertexShader = device.CreateVertexShader(vertexCode, null);
			_pixelShader = device.CreatePixelShader(pixelCode, null);
			_inputLayout = device.CreateInputLayout(
				[
					new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
					new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
					new InputElementDescription("PLACE", 0, Format.R32G32B32A32_Float, 0, 1, InputClassification.PerInstanceData, 1),
					new InputElementDescription("LOOK", 0, Format.R32G32B32A32_Float, 16, 1, InputClassification.PerInstanceData, 1)
				],
				vertexCode);
			_rasterizer = device.CreateRasterizerState(new RasterizerDescription(CullMode.Back, FillMode.Solid)
			{
				FrontCounterClockwise = true
			});

			var (vertices, indices) = CreateTorus();
			_indexCount = (uint)indices.Length;
			_vertices = CreateBuffer(vertices, BindFlags.VertexBuffer);
			_indices = CreateBuffer(indices, BindFlags.IndexBuffer);
			_instances = CreateBuffer(_instanceData, BindFlags.VertexBuffer);

			var view = Matrix4x4.CreateLookAt(Eye, Vector3.Zero, Vector3.UnitY);
			var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, (float)Width / Height, 1, 100);
			_camera = CreateBuffer([new Camera(view * projection, new Vector4(Eye, 1))], BindFlags.ConstantBuffer);

			var rng = new Random(2);
			for (var i = 0; i < ClunkyPhysics.Count; i++)
			{
				_colors[i] = new Vector3(rng.NextSingle(), rng.NextSingle(), rng.NextSingle()) * 0.8f + new Vector3(0.2f);
				_sizes[i] = 0.4f + rng.NextSingle() * 0.6f;
				_angles[i] = rng.NextSingle() * MathF.Tau;
			}
		}

		/// <summary>1フレーム描き、GPUが描き終わるまで待つ。絵は物理演算の状態で決まるので、フレーム番号は使わない。</summary>
		public void Draw(int frame)
		{
			UpdateInstances();

			var context = _gpu.Context;
			context.ClearRenderTargetView(_targetView, new Color4(0.02f, 0.02f, 0.05f, 1));
			context.ClearDepthStencilView(_depthView, DepthStencilClearFlags.Depth, 1, 0);
			context.OMSetRenderTargets(_targetView, _depthView);
			context.RSSetViewport(0, 0, Width, Height, 0, 1);
			context.RSSetState(_rasterizer);
			context.IASetInputLayout(_inputLayout);
			context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
			context.IASetVertexBuffer(0, _vertices, (uint)Marshal.SizeOf<Vertex>(), 0);
			context.IASetVertexBuffer(1, _instances, (uint)Marshal.SizeOf<Instance>(), 0);
			context.IASetIndexBuffer(_indices, Format.R32_UInt, 0);
			context.VSSetShader(_vertexShader);
			context.VSSetConstantBuffer(0, _camera);
			context.PSSetShader(_pixelShader);
			context.PSSetConstantBuffer(0, _camera);
			context.DrawIndexedInstanced(_indexCount, ClunkyPhysics.Count, 0, 0, 0);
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
			_camera.Dispose();
			_instances.Dispose();
			_indices.Dispose();
			_vertices.Dispose();
			_rasterizer.Dispose();
			_inputLayout.Dispose();
			_pixelShader.Dispose();
			_vertexShader.Dispose();
			_depthView.Dispose();
			_depth.Dispose();
			_targetView.Dispose();
			_texture.Dispose();
		}

		private void UpdateInstances()
		{
			for (var i = 0; i < ClunkyPhysics.Count; i++)
			{
				var color = _physics.Moved[i] ? _colors[i] : StoppedColor;
				_instanceData[i] = new Instance(
					new Vector4(_physics.Positions[i], _sizes[i]),
					new Vector4(color, _angles[i] + _physics.Travels[i]));
			}
			_gpu.Context.UpdateSubresource(_instanceData, _instances, 0, 0, 0, null);
		}

		private ID3D11Buffer CreateBuffer<T>(T[] data, BindFlags bindFlags) where T : unmanaged
		{
			return _gpu.Device.CreateBuffer(
				data,
				bindFlags,
				ResourceUsage.Default,
				CpuAccessFlags.None,
				ResourceOptionFlags.None,
				0,
				0);
		}

		private static byte[] LoadShaderSource()
		{
			using var stream = typeof(Scene3D).Assembly.GetManifestResourceStream("Scene3D.hlsl")!;
			using var memory = new MemoryStream();
			stream.CopyTo(memory);
			return memory.ToArray();
		}

		// string を渡すオーバーロードは、文字数をバイト数として扱うらしく、日本語コメントがあると末尾が切れる。必ずバイト列で渡す
		private static Blob CompileShader(byte[] source, string entryPoint, string profile)
		{
			var result = Compiler.Compile(
				source.AsSpan(),
				null!,
				null!,
				entryPoint,
				"Scene3D.hlsl",
				profile,
				ShaderFlags.OptimizationLevel3,
				EffectFlags.None,
				out Blob? code,
				out Blob? error);
			using (error)
			{
				if (result.Failure) throw new InvalidOperationException(error?.AsString() ?? result.ToString());
			}
			return code!;
		}

		private static (Vertex[] Vertices, uint[] Indices) CreateTorus()
		{
			const float RingRadius = 0.7f;
			const float SideRadius = 0.3f;
			var vertices = new List<Vertex>();
			var indices = new List<uint>();
			for (var ring = 0; ring < RingCount; ring++)
			{
				var (ringSin, ringCos) = MathF.SinCos(MathF.Tau * ring / RingCount);
				for (var side = 0; side < SideCount; side++)
				{
					var (sideSin, sideCos) = MathF.SinCos(MathF.Tau * side / SideCount);
					var normal = new Vector3(ringCos * sideCos, ringSin * sideCos, sideSin);
					var center = new Vector3(ringCos, ringSin, 0) * RingRadius;
					vertices.Add(new Vertex(center + normal * SideRadius, normal));

					var a = (uint)(ring * SideCount + side);
					var b = (uint)((ring + 1) % RingCount * SideCount + side);
					var c = (uint)((ring + 1) % RingCount * SideCount + (side + 1) % SideCount);
					var d = (uint)(ring * SideCount + (side + 1) % SideCount);
					indices.AddRange([a, b, c, a, c, d]);
				}
			}
			return (vertices.ToArray(), indices.ToArray());
		}

		private readonly record struct Vertex(Vector3 Position, Vector3 Normal);

		private readonly record struct Instance(Vector4 Place, Vector4 Look);

		private readonly record struct Camera(Matrix4x4 ViewProjection, Vector4 Eye);
	}
}
