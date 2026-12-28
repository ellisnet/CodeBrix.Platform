using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;
using Windows.Foundation;

namespace Windows.Graphics.Interop.Direct2D;

internal static class D2D1Helpers
{
	public static GfxPathFillType ToSkia(this D2D1FillMode mode) => mode is D2D1FillMode.Alternate ? GfxPathFillType.EvenOdd : GfxPathFillType.Winding;

	public static GfxPoint ToSkia(this Point point) => new((float)point.X, (float)point.Y);

	// Enum members are in the reverse order so we can't cast directly
	public static GfxPathDirection ToSkia(this D2D1SweepDirection direction) => direction is D2D1SweepDirection.CounterClockwise ? GfxPathDirection.CounterClockwise : GfxPathDirection.Clockwise;

	public static GfxPathArcSize ToSkia(this D2D1ArcSize size) => (GfxPathArcSize)size;
}
