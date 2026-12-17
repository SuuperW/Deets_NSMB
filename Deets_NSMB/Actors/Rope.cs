using System.Collections.Generic;
using LibNW;

namespace Deets_NSMB
{
	internal class Rope
	{
		public record class RopePointInfo(fx32 x, fx32 y, bool isBuggy)
		{ }

		public static IEnumerable<RopePointInfo> GetPoints(Instance rope)
		{
			Instance pendulum = rope.Get("pendulum")!;
			Instance segmentPoints = pendulum.Get("segmentPoint")!;
			fx32 totalLength = (fx32)pendulum.Get("length")!;

			fx32 eight = new(0x8000);

			int segmentId = -1;
			fx32 segmentLength = 0;
			fx32 segmentX = 0, segmentY = 0;

			fx32 curPointLength = new(0x4000);
			fx32 curSegDistance = new(0x4000);
			while (curPointLength < totalLength)
			{
				// Check if we're on the next segment, if so update related values.
				// There is a NSMB bug with the segment angle and sine/cosine; the first point of a segment uses previous angle + current angle.
				short segmentAngle = segmentId >= 0 ? (short)pendulum.Get($"segmentAngle.{segmentId}")! : (short)0;
				bool bug = false;
				if (curSegDistance >= segmentLength)
				{
					curSegDistance -= segmentLength;
					segmentId++;
					if (segmentId > 2) throw new System.Exception("Rope has invalind segment lengths.");
					segmentX = (fx32)segmentPoints.Get($"{segmentId}.x")!;
					segmentY = (fx32)segmentPoints.Get($"{segmentId}.y")!;
					segmentLength = (fx32)pendulum.Get($"segmentLength.{segmentId}")!;
					segmentAngle += (short)pendulum.Get($"segmentAngle.{segmentId}")!;
					bug = true;
				}
				fx32 sine = Trig.Sin(segmentAngle);
				fx32 cosine = -Trig.Cos(segmentAngle);

				yield return new(
					x: sine * curSegDistance + segmentX,
					y: cosine * curSegDistance + segmentY,
					isBuggy: bug);

				curPointLength += eight;
				curSegDistance += eight;
			}
		}
	}
}
