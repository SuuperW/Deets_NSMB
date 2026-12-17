using System.Drawing;

using LibNW;

namespace Deets_NSMB
{
	public class CamData
	{
		public required fx32 x;
		public required fx32 y;
		public required fx32 scale;
		public required int frame;
		public required uint wrapX;

		public static CamData Empty = new() { frame = -1, x = 0, y = 0, scale = 0, wrapX = uint.MaxValue };

		public Rectangle TransformToEmuSurface(fx32 x, fx32 y, fx32 width, fx32 height)
		{
			if (scale.ReinterpretInt() == 0) return new(0, 0, 0, 0);
			// width and height are minus 1 because BizHawk does +1 for all sizes
			return new(
				x: (((x - this.x) & wrapX) / scale).Truncate(),
				y: ((-y - this.y) / scale).Truncate(),
				width: (width / scale).Truncate() - 1,
				height: (height / scale).Truncate() - 1);
		}

		public Point TransformToEmuSurface(fx32 x, fx32 y)
		{
			if (scale.ReinterpretInt() == 0) return new(0, 0);
			return new(
				x: (((x - this.x) & wrapX) / scale).Truncate(),
				y: ((-y - this.y) / scale).Truncate());
		}
	}
}
