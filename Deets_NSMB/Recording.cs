using System;
using System.Collections.Generic;
using System.IO;
using BizHawk.Client.EmuHawk;

namespace Deets_NSMB
{
	using LevelDictionary = Dictionary<int, BasicWatchesData>;

	/// <summary>
	/// All frames here are based on Game::sceneTimer
	/// </summary>
	internal class Recording
	{
		Dictionary<uint, LevelDictionary> _dataByLevel = new();

		private LevelDictionary GetLevel(uint levelId)
		{
			if (_dataByLevel.TryGetValue(levelId, out LevelDictionary level))
				return level;

			return _dataByLevel[levelId] = new();
		}

		public void Set(uint levelId, BasicWatchesData data)
		{
			GetLevel(levelId)[data.sceneFrame] = data;
		}

		public BasicWatchesData? Get(uint levelId, int frame)
		{
			BasicWatchesData? ret = null;
			GetLevel(levelId).TryGetValue(frame, out ret);
			return ret;
		}

		public bool TryGet(uint levelId, int frame, out BasicWatchesData data)
		{
			data = Get(levelId, frame)!;
			return data != null;
		}

		public void ClearLevel(uint levelId)
		{
			GetLevel(levelId).Clear();
		}

		public void ClearAll()
		{
			_dataByLevel.Clear();
		}

		public void Save(string filename)
		{
			using FileStream fs = File.OpenWrite(filename);
			using BinaryWriter bw = new(fs);

			bw.Write(3); // version

			bw.Write(_dataByLevel.Count);
			foreach (var kvp in _dataByLevel)
			{
				LevelDictionary level = kvp.Value;
				bw.Write(kvp.Key);
				bw.Write(level.Count);
				foreach (var kvp2 in level)
				{
					bw.Write(kvp2.Key);
					kvp2.Value.Save(bw);
				}
			}
		}

		public void SaveSingle(string filename, uint levelId)
		{
			using FileStream fs = File.OpenWrite(filename);
			using BinaryWriter bw = new(fs);

			bw.Write(3); // version

			bw.Write(1); // level count

			LevelDictionary level = GetLevel(levelId);		
			bw.Write(levelId);
			bw.Write(level.Count);
			foreach (var kvp in level)
			{
				bw.Write(kvp.Key);
				kvp.Value.Save(bw);
			}
		}

		public static Recording Load(string filename)
		{
			Recording rec = new();

			using FileStream fs = File.OpenRead(filename);
			using BinaryReader br = new(fs);

			int version = br.ReadInt32();
			if (version < 2 || version > 3) throw new Exception("Invalid version found.");
			
			int levelCount = br.ReadInt32();
			Console.WriteLine($"Level count: {levelCount}");
			for (int i = 0; i < levelCount; i++)
			{
				uint levelId = br.ReadUInt32();
				int count = br.ReadInt32();
				Console.WriteLine($"Level {levelId:x} has {count}");
				LevelDictionary level = rec.GetLevel(levelId);
				for (int j = 0; j < count; j++)
				{
					int frame = br.ReadInt32();
					level[frame] = BasicWatchesData.Load(br, version);
				}
			}

			return rec;
		}
	}
}
