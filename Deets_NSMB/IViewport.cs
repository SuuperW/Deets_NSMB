using System.Drawing;
using LibNW;

namespace Deets_NSMB
{
	internal interface IViewport
	{
		bool IsOverlay { get; }

		void DrawRectangle(fx32 x, fx32 y, fx32 width, fx32 height, Color lineColor, Color? fillColor = null);

		void DrawBox(fx32 x1, fx32 y1, fx32 x2, fx32 y2, Color lineColor, Color? fillColor = null);

		void DrawLine(fx32 x1, fx32 y1, fx32 x2, fx32 y2, Color color);

		void DrawPoint(fx32 x, fx32 y, Color color);
	}
}
