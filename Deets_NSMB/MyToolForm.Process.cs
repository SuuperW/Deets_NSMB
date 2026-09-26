using System;
using System.Collections.Generic;
using System.Drawing;

using BizHawk.Client.Common;

using LibNW;

namespace Deets_NSMB
{
	internal partial class MyToolForm
	{
		private Dictionary<int, Action<Instance>> ActorFunctions = new();

		private void ProcessActor(Instance actor)
		{
			if (!_drawObjectsBox.Checked) return;

			CamData cam = GetDelayedCameraData();
			if (cam.frame == -1) return;

			Instance actorCategory = actor.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) != 0) // StageEntity
			{
				Collider collider = Collider.Read(actor.Cast(G.Library.GetType("StageEntity")!));
				if (collider.width.ReinterpretInt() == 0) return;
				// draw it
				fx32 left = collider.x - collider.width;
				fx32 top = collider.y + collider.height;
				Rectangle rect = cam.TransformToEmuSurface(left, top, collider.width * 2, collider.height * 2);
				Gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height,
					line: Color.Red,
					surfaceID: DisplaySurfaceID.EmuCore);
			}
		}

		private void ProcessSnowBank(Instance snowBank)
		{
			CamData cam = GetDelayedCameraData();
			if (cam.frame == -1) return;
			snowBank = snowBank.Cast(G.Library.GetType("SnowBank")!);

			fx32 baseX = (fx32)snowBank.Get("position.x")!;
			fx32 baseY = (fx32)snowBank.Get("position.y")!;
			
			Instance segment = snowBank.Get("segments.0")!;
			int segmentId = 0;
			while (true)
			{
				fx32 startX = (fx32)segment.Get("start.x")! + baseX;
				fx32 startY = (fx32)segment.Get("start.y")! + baseY;
				fx32 endX = (fx32)segment.Get("end.x")! + baseX;
				fx32 endY = (fx32)segment.Get("end.y")! + baseY;

				Point start = cam.TransformToEmuSurface(startX, startY);
				Point end = cam.TransformToEmuSurface(endX, endY);
				Gui.DrawLine(start.X, start.Y, end.X, end.Y, Color.Black, DisplaySurfaceID.EmuCore);

				Instance nextPtr = segment.Get("next")!;
				if (Memory.ReadU32(nextPtr.address) == 0)
					break;
				segmentId++;
				segment = snowBank.Get($"segments.{segmentId}")!;
			}
		}
	}
}
