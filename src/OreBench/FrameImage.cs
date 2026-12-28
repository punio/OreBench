namespace OreBench
{
	/// <summary>描いた絵1枚分。1画素4バイト(BGRA)で、上の行から隙間なく並ぶ。</summary>
	internal sealed record FrameImage(byte[] Pixels, int Width, int Height)
	{
		public void SaveBmp(string path)
		{
			const int HeaderSize = 54;
			using var writer = new BinaryWriter(File.Create(path));
			writer.Write((ushort)0x4D42); // "BM"
			writer.Write(HeaderSize + Pixels.Length);
			writer.Write(0);
			writer.Write(HeaderSize);
			writer.Write(40);
			writer.Write(Width);
			writer.Write(-Height); // 負にすると上の行から並ぶ
			writer.Write((ushort)1);
			writer.Write((ushort)32);
			writer.Write(new byte[24]);
			writer.Write(Pixels);
		}
	}
}
