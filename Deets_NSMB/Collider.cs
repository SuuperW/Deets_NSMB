using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using LibNW;

namespace Deets_NSMB
{
	internal class Collider
	{
		public required fx32 x;
		public required fx32 y;
		public required fx32 width;
		public required fx32 height;
		public required int shape;
		//public required int collisionType;

		public static Collider Empty = new() { x = 0, y = 0, width = 0, height = 0, shape = 0 };

		public static Collider Read(Instance stageActor)
		{
			if (stageActor.type.Name != "StageActor" && !stageActor.type.ListSubtypes().Any(t => t.Name == "StageActor")) return Empty; //throw new Exception("Object instacne is not type StageActor");

			Instance objPosition = stageActor.Get("position")!;
			Instance colRect = stageActor.Get("activeCollider.config.rect")!;
			return new()
			{
				x = (fx32)objPosition.Get("x")! + (fx32)colRect.Get("x")!,
				y = (fx32)objPosition.Get("y")! + (fx32)colRect.Get("y")!,
				width = (fx32)colRect.Get("halfWidth")!,
				height = (fx32)colRect.Get("halfHeight")!,
				shape = (int)stageActor.Get("activeCollider.shape")!,
				// collisionType = (int)stageEntity.Get("collisionType")!,
			};
		}
	}
}
