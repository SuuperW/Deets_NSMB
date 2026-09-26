using System;

using BizHawk.Client.Common;

using LibNW;

namespace Deets_NSMB
{
	internal class BasicWatchesData
	{
		public required MarioData mario;
		// maybe these two should also be in MarioData
		public required fx32 velX;
		public required fx32 velY;

		public required int frame;

		public static BasicWatchesData? Get(IMemoryApi memory)
		{
			MarioData? marioData = MarioData.Get(memory);
			if (marioData == null) return null;

			ReadInfo ri = StructReader.Get("Game::players", memory, G.Symbols) ?? throw new Exception("no Game::players symbol");
			Instance mario = ri.GetInstance().Get("0.0")!; // array[0] of pointers[0]

			ri = StructReader.Get("Game::actorTimer2", memory, G.Symbols) ?? throw new Exception("no Game::actorTimer2 symbol");
			int frame = (int)ri.GetInstance();

			return new()
			{
				mario = marioData,
				velX = (fx32)mario.Get("velH")!,
				velY = (fx32)mario.Get("velocity.y")!,
				frame = frame,
			};
		}

		public static BasicWatchesData Empty()
		{
			return new()
			{
				mario = MarioData.Empty(),
				velX = 0,
				velY = 0,
				frame = 0,
			};
		}
	}
}
