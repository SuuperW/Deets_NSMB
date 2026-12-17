using System;
using System.IO;
using BizHawk.Client.Common;

using LibNW;

namespace Deets_NSMB
{
	internal class MarioData
	{
		public required fx32 x;
		public required fx32 y;
		public required fx32 width;
		public required fx32 height;

		public static MarioData? Get(IMemoryApi memory)
		{
			if (!G.InLevel) return null;

			ReadInfo ri = StructReader.Get("Game::players", memory, G.Symbols) ?? throw new Exception("no Game::players symbol");
			Instance? mario = ri.GetInstance().Get("0.0"); // array[0] of pointers[0]
			if (mario == null) return null;

			Instance position = mario.Get("position")!;
			Instance sensors = mario.Get("sensors")!;
			return new()
			{
				x = (fx32)position.Get("x")!,
				y = (fx32)position.Get("y")!,
				width = (fx32)sensors.Get("side.x")!,
				height = (fx32)sensors.Get("top.y")!,
			};
		}

		public static MarioData Empty()
		{
			return new()
			{
				x = 0, y = 0,
				width = 0, height = 0,
			};
		}

		public void Save(BinaryWriter bw)
		{
			bw.Write(x.ReinterpretInt());
			bw.Write(y.ReinterpretInt());
			bw.Write(width.ReinterpretInt());
			bw.Write(height.ReinterpretInt());
		}

		public static MarioData Load(BinaryReader br)
		{
			int x = br.ReadInt32();
			int y = br.ReadInt32();
			int width = br.ReadInt32();
			int height = br.ReadInt32();
			return new() {
				x = new(x),
				y = new(y),
				width = new(width),
				height = new(height),
			};
		}
	}
}
