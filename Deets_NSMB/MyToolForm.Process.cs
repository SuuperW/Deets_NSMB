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
			CamData cam = GetDelayedCameraData();
			if (cam.frame == -1) return;

			Instance actorCategory = actor.Get("actorCategory")!;
			if (((int)actorCategory & 0x80) != 0) // StageEntity
			{
				Collider collider = Collider.Read(actor.Cast(_typeLibrary.GetType("StageEntity")!));
				if (collider.width.ReinterpretInt() == 0) return;
				// draw it
				fx32 left = collider.x - collider.width;
				fx32 top = collider.y + collider.height;
				Rectangle rect = cam.TransformToEmuSurface(left, top, collider.width, collider.height);
				Gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height,
					line: Color.Red,
					surfaceID: DisplaySurfaceID.EmuCore);
			}
		}

		private void ProcessQuickSnow(Instance quickSnow)
		{
			CamData cam = GetDelayedCameraData();
			if (cam.frame == -1) return;
			quickSnow = quickSnow.Cast(_typeLibrary.GetType("QuickSnow")!);

			//Gui.DrawRectangle((int)(double)quickSnow.Get("position.x")!, (int)(double)quickSnow.Get("position.y")!, 20, 20, Color.Black, null, DisplaySurfaceID.EmuCore);
			fx32 baseX = (fx32)quickSnow.Get("position.x")!;
			fx32 baseY = (fx32)quickSnow.Get("position.y")!;
			
			Instance segment = quickSnow.Get("segments.0")!;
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
				segment = quickSnow.Get($"segments.{segmentId}")!;
			}
		}
	}
}
