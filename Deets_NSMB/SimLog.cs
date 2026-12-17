using System.Collections.Generic;
using System.Linq;
using System.Text;

using LibNW;

using Source = Deets_NSMB.RngForm.RngSource;
using RngEvent = Deets_NSMB.RngForm.RngEvent;
using System.Windows.Forms;

namespace Deets_NSMB
{
	internal class SimLog
	{
		private class LavaBubbleLog
		{
			public int spawnFrame;
			public int despawnFrame;
			public int spawnHeight;
			public int leapHeight;
			public uint address;
		}

		private List<(int, int)> events = new();
		private List<LavaBubbleLog> lavaBubbles = new();

		public bool active = false;

		private static readonly Source[] sourcesSingleRng = [ Source.Jump, Source.CoinBubble, Source.ObstacleBubble ];

		public void AddRngEvent(RngEvent e)
		{
			if (sourcesSingleRng.Contains(e.source))
				events.Add(new(G.ActorFrame, 1));
			else if (e.source == Source.Bubbles)
			{
				events.Add(new(G.ActorFrame, 2));
			}
			else if  (e.source == Source.BrokenBlock)
			{
				int count = int.Parse(e.result.Substring(0, e.result.IndexOf(' ')));
				events.Add(new(G.ActorFrame, count));
			}

			// combine same-frame events
			if (events.Count >= 2 && events[events.Count - 1].Item1 == events[events.Count - 2].Item1)
			{
				var tuple = events[events.Count - 2];
				events[events.Count - 2] = new(tuple.Item1, tuple.Item2 + events[events.Count - 1].Item2);
				events.RemoveAt(events.Count - 1);
			}
		}

		private static readonly int[] leapHeights = [ 0x1000, 0x2400, 0x3000, 0x3800, 0x4000, 0x4800, 0x4e00, 0x5400, 0x5a00, 0x6000, 0x6600, 0x6a00, 0x6e00, 0x7400, 0x7800, 0x7c00, 0x800 ];
		public void AddSpawn(Instance obj, int frame)
		{
			string? objTypeName = G.GetBaseSupertypeName(obj);
			obj = G.GetBaseSupertype(obj);
			if (objTypeName == "LavaBubble")
			{
				if (lavaBubbles.FirstOrDefault(b => b.address == obj.address && b.despawnFrame == -1) != null)
				{
					MessageBox.Show("Spawned already-spawned Lava Bubble. Stopping log.");
					active = false;
					return;
				}

				int poolHeight = ((fx32)G.Get("Stage::liquidPosition.0")).ReinterpretInt() - 0x14000;
				int spawnHeight = ((fx32)obj.Get("initialPositionY")!).ReinterpretInt() - poolHeight;
				lavaBubbles.Add(new()
				{
					spawnFrame = frame,
					despawnFrame = -1,
					spawnHeight = spawnHeight,
					leapHeight = leapHeights[(spawnHeight >> 0x10) + 1],
					address = obj.address,
				});
			}
		}
		public void AddDespawn(string type, int frame)
		{
			if (type == "LavaBubble")
			{
				// assuming they despawn in the same order as they spawn
				LavaBubbleLog? bubble = lavaBubbles.FirstOrDefault(b => b.despawnFrame == -1);
				if (bubble == null)
				{
					MessageBox.Show("Despawned non-spawned lava bubble. Stopping log.");
					active = false;
					return;
				}
				bubble.despawnFrame = frame;
			}
		}

		public string GetLogString()
		{
			StringBuilder sb = new();
			sb.Append("RNG Events: ");
			foreach (var tuple in events)
				sb.Append(tuple.Item1).Append(", ").Append(tuple.Item2).Append(", ");
			sb.Append("\nLava Bubbles: ");
			foreach (LavaBubbleLog bubble in lavaBubbles)
				sb.Append("{ ").Append($"{bubble.spawnFrame}, {bubble.despawnFrame}, 0x{bubble.spawnHeight:x}, 0x{bubble.leapHeight:x}").Append(" }, ");

			return sb.ToString();
		}
	}
}
