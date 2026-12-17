using System.Drawing;
using BizHawk.Client.Common;
using LibNW;

namespace Deets_NSMB
{
	internal class GameOverlayViewport : IViewport
	{
		public required IGuiApi gui;
		public CamData cam = CamData.Empty;

		public bool IsOverlay => true;

		public void DrawLine(fx32 x1, fx32 y1, fx32 x2, fx32 y2, Color color)
		{
			if (cam.frame == -1) return;

			Point start = cam.TransformToEmuSurface(x1, y1);
			Point end = cam.TransformToEmuSurface(x2, y2);
			gui.DrawLine(start.X, start.Y, end.X, end.Y, Color.Black, DisplaySurfaceID.EmuCore);
		}

		public void DrawRectangle(fx32 x, fx32 y, fx32 width, fx32 height, Color lineColor, Color? fillColor = null)
		{
			if (cam.frame == -1) return;

			Rectangle rect = cam.TransformToEmuSurface(x, y, width, height);
			gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height, lineColor, fillColor, surfaceID: DisplaySurfaceID.EmuCore);
		}

		public void DrawBox(fx32 x1, fx32 y1, fx32 x2, fx32 y2, Color lineColor, Color? fillColor = null)
		{
			if (cam.frame == -1) return;

			// DrawRectangle can't do negative sizes
			if (x2 < x1) { fx32 temp = x1; x1 = x2; x2 = temp; }
			if (y2 > y1) { fx32 temp = y1; y1 = y2; y2 = temp; }

			Rectangle rect = cam.TransformToEmuSurface(x1, y1, x2 - x1, y1 - y2);
			gui.DrawRectangle(rect.X, rect.Y, rect.Width, rect.Height, lineColor, fillColor, surfaceID: DisplaySurfaceID.EmuCore);
		}

		public void DrawPoint(fx32 x, fx32 y, Color color)
		{
			if (cam.frame == -1) return;

			Point p = cam.TransformToEmuSurface(x, y);
			gui.DrawPixel(p.X, p.Y, color, surfaceID: DisplaySurfaceID.EmuCore);
		}
	}
}
