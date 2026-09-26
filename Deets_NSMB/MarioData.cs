using System;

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
			ReadInfo ri = StructReader.Get("Game::players", memory, G.Symbols) ?? throw new Exception("no Game::players symbol");
			Instance mario = ri.GetInstance().Get("0.0")!; // array[0] of pointers[0]
			if (mario == null) return null; // seems never, might want to find some in-level detection method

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
	}
}
