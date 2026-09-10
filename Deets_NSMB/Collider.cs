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
		public required int collisionType;

		public static Collider Read(Instance stageEntity)
		{
			// TODO: assert the instance is a StageEntity
			Instance objPosition = stageEntity.Get("position")!;
			Instance colRect = stageEntity.Get("activeCollider.config.rect")!;
			return new()
			{
				x = (fx32)objPosition.Get("x")! + (fx32)colRect.Get("x")!,
				y = (fx32)objPosition.Get("y")! + (fx32)colRect.Get("y")!,
				width = (fx32)colRect.Get("halfWidth")!,
				height = (fx32)colRect.Get("halfHeight")!,
				shape = (int)stageEntity.Get("activeCollider.shape")!,
				collisionType = (int)stageEntity.Get("collisionType")!,
			};
		}
	}
}
