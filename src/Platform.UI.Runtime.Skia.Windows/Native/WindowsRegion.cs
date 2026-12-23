using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Graphics.GdiPlus;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// A window region made of a Skia path. GDI+ turns the curves into a region.
/// </summary>
internal sealed unsafe class WindowsRegion : IDisposable
{
	private HRGN _handle;

	private WindowsRegion(HRGN handle) => _handle = handle;

	/// <summary>Creates a region.</summary>
	/// <param name="path">The outline, in raw pixels.</param>
	/// <param name="hwnd">A window on the screen the region is for.</param>
	/// <returns>The region, or null (and an error in the log) when it cannot be made.</returns>
	internal static WindowsRegion? Create(SKPath path, HWND hwnd)
	{
		GpPath* outline = null;
		GpRegion* region = null;
		GpGraphics* graphics = null;
		try
		{
			// The clip path the framework gives is never inverted on this head.
			var mode = path.FillType is SKPathFillType.Winding ? FillMode.FillModeWinding : FillMode.FillModeAlternate;
			if (!Check(PInvoke.GdipCreatePath(mode, &outline), nameof(PInvoke.GdipCreatePath))
				|| !AddPath(outline, path)
				|| !Check(PInvoke.GdipCreateRegionPath(outline, &region), nameof(PInvoke.GdipCreateRegionPath))
				|| !Check(PInvoke.GdipCreateFromHWND(hwnd, &graphics), nameof(PInvoke.GdipCreateFromHWND)))
			{
				return null;
			}

			HRGN handle;
			return Check(PInvoke.GdipGetRegionHRgn(region, graphics, &handle), nameof(PInvoke.GdipGetRegionHRgn)) ? new WindowsRegion(handle) : null;
		}
		finally
		{
			if (graphics is not null)
			{
				_ = PInvoke.GdipDeleteGraphics(graphics);
			}

			if (region is not null)
			{
				_ = PInvoke.GdipDeleteRegion(region);
			}

			if (outline is not null)
			{
				_ = PInvoke.GdipDeletePath(outline);
			}
		}
	}

	/// <summary>Cuts a window to the region.</summary>
	/// <param name="hwnd">The window.</param>
	/// <returns>True when it worked.</returns>
	internal bool ApplyTo(HWND hwnd)
	{
		if (PInvoke.SetWindowRgn(hwnd, _handle, true) == 0)
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetWindowRgn)} failed: {WindowsHelper.GetErrorMessage()}");
			return false;
		}

		// The region belongs to the system now.
		_handle = default;
		return true;
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (!_handle.IsNull)
		{
			_ = PInvoke.DeleteObject((HGDIOBJ)_handle);
			_handle = default;
		}
	}

	private static bool AddPath(GpPath* outline, SKPath path)
	{
		using var iterator = path.CreateIterator(forceClose: true);
		Span<SKPoint> points = stackalloc SKPoint[4];
		while (true)
		{
			switch (iterator.Next(points))
			{
				case SKPathVerb.Move:
					// The next segment names its own start; without this it would be joined to the last figure.
					if (!Check(PInvoke.GdipStartPathFigure(outline), nameof(PInvoke.GdipStartPathFigure)))
					{
						return false;
					}

					break;
				case SKPathVerb.Line:
					if (!Check(PInvoke.GdipAddPathLine(outline, points[0].X, points[0].Y, points[1].X, points[1].Y), nameof(PInvoke.GdipAddPathLine)))
					{
						return false;
					}

					break;
				case SKPathVerb.Quad:
					if (!AddQuad(outline, points[0], points[1], points[2]))
					{
						return false;
					}

					break;
				case SKPathVerb.Conic:
					if (!AddConic(outline, points[0], points[1], points[2], iterator.ConicWeight()))
					{
						return false;
					}

					break;
				case SKPathVerb.Cubic:
					if (!AddCubic(outline, points[0], points[1], points[2], points[3]))
					{
						return false;
					}

					break;
				case SKPathVerb.Close:
					if (!Check(PInvoke.GdipClosePathFigure(outline), nameof(PInvoke.GdipClosePathFigure)))
					{
						return false;
					}

					break;
				default:
					return true;
			}
		}
	}

	private static bool AddConic(GpPath* outline, SKPoint start, SKPoint control, SKPoint end, float weight)
	{
		// Two quadratic curves are enough for a quarter of an ellipse, which is what a weight below 1 stands for here.
		var power = weight < 1 ? 1 : 5;
		var points = new SKPoint[(2 << power) + 1];
		var count = SKPath.ConvertConicToQuads(start, control, end, weight, points, power);

		// Neighbouring curves share a point.
		for (var i = 0; i < count; i++)
		{
			if (!AddQuad(outline, points[2 * i], points[(2 * i) + 1], points[(2 * i) + 2]))
			{
				return false;
			}
		}

		return true;
	}

	private static bool AddQuad(GpPath* outline, SKPoint start, SKPoint control, SKPoint end)
	{
		// The control points of the same curve as a cubic one: two thirds of the way from each end.
		return AddCubic(outline, start, TowardsControl(start), TowardsControl(end), end);

		SKPoint TowardsControl(SKPoint point) => new(point.X + ((control.X - point.X) * 2 / 3), point.Y + ((control.Y - point.Y) * 2 / 3));
	}

	private static bool AddCubic(GpPath* outline, SKPoint start, SKPoint control1, SKPoint control2, SKPoint end)
		=> Check(PInvoke.GdipAddPathBezier(outline, start.X, start.Y, control1.X, control1.Y, control2.X, control2.Y, end.X, end.Y), nameof(PInvoke.GdipAddPathBezier));

	private static bool Check(Status status, string function)
	{
		if (status == Status.Ok)
		{
			return true;
		}

		typeof(WindowsRegion).LogError()?.Error($"{function} failed: {status}");
		return false;
	}
}
