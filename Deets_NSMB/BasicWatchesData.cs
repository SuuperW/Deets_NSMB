using System;
using System.IO;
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

		public required int sceneFrame;
		public required int actorFrame;

		public static BasicWatchesData? Get(IMemoryApi memory)
		{
			MarioData? marioData = MarioData.Get(memory);
			if (marioData == null) return null;

			ReadInfo ri = StructReader.Get("Game::players", memory, G.Symbols) ?? throw new Exception("no Game::players symbol");
			Instance mario = ri.GetInstance().Get("0.0")!; // array[0] of pointers[0]

			ri = StructReader.Get("Game::sceneTimer", memory, G.Symbols) ?? throw new Exception("no Game::sceneTimer symbol");
			int frameS = (int)ri.GetInstance();
			ri = StructReader.Get("Game::actorTimer2", memory, G.Symbols) ?? throw new Exception("no Game::actorTimer2 symbol");
			int frameA = (int)ri.GetInstance();

			return new()
			{
				mario = marioData,
				velX = (fx32)mario.Get("velH")!,
				velY = (fx32)mario.Get("velocity.y")!,
				sceneFrame = frameS,
				actorFrame = frameA,
			};
		}

		public static BasicWatchesData Empty()
		{
			return new()
			{
				mario = MarioData.Empty(),
				velX = 0,
				velY = 0,
				sceneFrame = 0,
				actorFrame = 0,
			};
		}

		public void Save(BinaryWriter bw)
		{
			mario.Save(bw);

			bw.Write(velX.ReinterpretInt());
			bw.Write(velY.ReinterpretInt());
			bw.Write(actorFrame);
			bw.Write(sceneFrame);
		}

		public static BasicWatchesData Load(BinaryReader br, int recordingVersion)
		{
			MarioData mario = MarioData.Load(br);
			int velX = br.ReadInt32();
			int velY = br.ReadInt32();
			int frameA = br.ReadInt32();
			int frameS = -1;
			if (recordingVersion > 2) frameS = br.ReadInt32();
			return new() {
				mario = mario,
				velX = new(velX),
				velY = new(velY),
				actorFrame = frameA,
				sceneFrame = frameS,
			};
		}
	}
}
