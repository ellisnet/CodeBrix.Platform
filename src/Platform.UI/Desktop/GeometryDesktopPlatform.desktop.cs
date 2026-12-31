#nullable enable

using System;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Media;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Media;
using CodeBrix.Platform.UI.Composition.Desktop;
using CodeBrix.Platform.UI.Contracts;
using CodeBrix.Platform.UI.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace CodeBrix.Platform.UI.Desktop;

/// <summary>
/// The Skia implementation of <see cref="IGeometryPlatform"/>: builds a <see cref="GfxPath"/> per geometry and hands
/// it out in a <see cref="SkiaGeometrySource2D"/>.
/// </summary>
internal sealed class GeometryDesktopPlatform : IGeometryPlatform
{
	/// <inheritdoc />
	public IGeometryPathBuilder CreatePathBuilder() => new PathBuilder();

	/// <inheritdoc />
	public IGeometrySource2D CreateGeometrySource(Geometry geometry) => new SkiaGeometrySource2D(new GfxPath(GetGfxPath(geometry)));

	/// <inheritdoc />
	public IGeometrySource2D? CreateFilledGeometrySource(Geometry geometry)
		=> GetFilledGfxPath(geometry) is { } filledPath ? new SkiaGeometrySource2D(filledPath) : null;

	/// <inheritdoc />
	public IGeometrySource2D CreateEllipse(Rect renderingArea)
	{
		using var path = new GfxPathBuilder();
		path.AddOval(new GfxRect((float)renderingArea.X, (float)renderingArea.Y, (float)renderingArea.Right, (float)renderingArea.Bottom));
		var geometry = new SkiaGeometrySource2D(path.Snapshot());

		return geometry;
	}

	/// <inheritdoc />
	public IGeometrySource2D CreateRectangle(Rect finalRect, double radiusX, double radiusY)
	{
		var offset = new Vector2((float)finalRect.Left, (float)finalRect.Top);
		var size = new Vector2((float)finalRect.Width, (float)finalRect.Height);

		var geometry = radiusX is 0 || radiusY is 0
			? CompositionGeometryDesktopPlatform.BuildRectangleGeometry(offset, size)
			: CompositionGeometryDesktopPlatform.BuildRoundedRectangleGeometry(offset, size, new Vector2((float)radiusX, (float)radiusY));

		return new SkiaGeometrySource2D(geometry);
	}

	/// <inheritdoc />
	public Rect GetTightBounds(IGeometrySource2D geometry) => ((SkiaGeometrySource2D)geometry).TightBounds.ToRect();

	/// <summary>
	/// Returns the <see cref="GfxPath"/> of <paramref name="geometry"/>. For a <see cref="StreamGeometry"/> this is the
	/// path the geometry holds (with its fill type updated), not a copy.
	/// </summary>
	/// <param name="geometry">The geometry.</param>
	/// <returns>The path.</returns>
	/// <exception cref="NotSupportedException">The geometry is of a kind that has no Skia path.</exception>
	internal static GfxPath GetGfxPath(Geometry geometry)
		=> geometry switch
		{
			StreamGeometry streamGeometry => GetGfxPath(streamGeometry),
			PathGeometry pathGeometry => GetGfxPath(pathGeometry, false),
			GeometryGroup geometryGroup => GetGfxPath(geometryGroup),
			LineGeometry lineGeometry => CompositionGeometryDesktopPlatform.BuildLineGeometry(lineGeometry.StartPoint.ToVector2(), lineGeometry.EndPoint.ToVector2()),
			RectangleGeometry rectangleGeometry => CompositionGeometryDesktopPlatform.BuildRectangleGeometry(offset: new Vector2((float)rectangleGeometry.Rect.X, (float)rectangleGeometry.Rect.Y), size: new Vector2((float)rectangleGeometry.Rect.Width, (float)rectangleGeometry.Rect.Height)),
			EllipseGeometry ellipseGeometry => CompositionGeometryDesktopPlatform.BuildEllipseGeometry(ellipseGeometry.Center.ToVector2(), new Vector2((float)ellipseGeometry.RadiusX, (float)ellipseGeometry.RadiusY)),
			// TODO: Can we mark Geometry as abstract?
			// While this will diverge from UWP, it doesn't seem to matter whether it's abstract or not because
			// this class doesn't have public constructors in UWP, which makes it not-inheritable either way.
			_ => throw new NotSupportedException($"Geometry {geometry} is not supported"),
		};

	/// <remarks>
	/// Note: Try not to depend on this. See the note in <see cref="CompositionSpriteShape.FillGeometry"/>
	/// </remarks>
	private static GfxPath? GetFilledGfxPath(Geometry geometry)
		=> geometry is PathGeometry pathGeometry ? GetGfxPath(pathGeometry, true) : null;

	private static GfxPath GetGfxPath(StreamGeometry streamGeometry)
	{
		var bezierPath = (GfxPath)streamGeometry.PlatformPath;
		bezierPath.FillType = streamGeometry.FillRule.ToSkiaFillType();
		return bezierPath;
	}

	private static GfxPath GetGfxPath(GeometryGroup geometryGroup)
	{
		using var path = new GfxPathBuilder();

		foreach (var geometry in geometryGroup.Children)
		{
			var geometryPath = GetGfxPath(geometry);
			path.AddPath(geometryPath);
		}

		path.FillType = geometryGroup.FillRule.ToSkiaFillType();
		return path.Snapshot();
	}

	private static GfxPath GetGfxPath(PathGeometry pathGeometry, bool skipUnfilled)
	{
		using var path = new GfxPathBuilder();

		foreach (PathFigure figure in pathGeometry.Figures)
		{
			if (skipUnfilled && !figure.IsFilled)
			{
				continue;
			}

			path.MoveTo((float)figure.StartPoint.X, (float)figure.StartPoint.Y);

			foreach (PathSegment segment in figure.Segments)
			{
				if (segment is LineSegment lineSegment)
				{
					path.LineTo((float)lineSegment.Point.X, (float)lineSegment.Point.Y);
				}
				else if (segment is BezierSegment bezierSegment)
				{
					path.CubicTo(
						 (float)bezierSegment.Point1.X, (float)bezierSegment.Point1.Y,
						 (float)bezierSegment.Point2.X, (float)bezierSegment.Point2.Y,
						 (float)bezierSegment.Point3.X, (float)bezierSegment.Point3.Y);
				}
				else if (segment is QuadraticBezierSegment quadraticBezierSegment)
				{
					path.QuadTo(
						 (float)quadraticBezierSegment.Point1.X, (float)quadraticBezierSegment.Point1.Y,
						 (float)quadraticBezierSegment.Point2.X, (float)quadraticBezierSegment.Point2.Y);
				}
				else if (segment is ArcSegment arcSegment)
				{
					path.ArcTo(
						 (float)arcSegment.Size.Width, (float)arcSegment.Size.Height,
						 (float)arcSegment.RotationAngle,
						 arcSegment.IsLargeArc ? CodeBrix.GraphicsCore.Skia.GfxPathArcSize.Large : CodeBrix.GraphicsCore.Skia.GfxPathArcSize.Small,
						 (arcSegment.SweepDirection == SweepDirection.Clockwise ? CodeBrix.GraphicsCore.Skia.GfxPathDirection.Clockwise : CodeBrix.GraphicsCore.Skia.GfxPathDirection.CounterClockwise),
						 (float)arcSegment.Point.X, (float)arcSegment.Point.Y);
				}
			}

			if (figure.IsClosed)
			{
				path.Close();
			}
		}

		path.FillType = pathGeometry.FillRule.ToSkiaFillType();

		return path.Snapshot();
	}

	/// <summary>
	/// Records the commands of a stream geometry context into a <see cref="GfxPathBuilder"/>.
	/// </summary>
	private sealed class PathBuilder : IGeometryPathBuilder
	{
		private readonly GfxPathBuilder bezierPath = new GfxPathBuilder();

		public void MoveTo(Point startPoint) => bezierPath.MoveTo(new CodeBrix.GraphicsCore.Skia.GfxPoint((float)startPoint.X, (float)startPoint.Y));

		public void LineTo(Point point) => bezierPath.LineTo((float)point.X, (float)point.Y);

		public void CubicTo(Point point1, Point point2, Point point3)
			=> bezierPath.CubicTo((float)point1.X, (float)point1.Y, (float)point2.X, (float)point2.Y, (float)point3.X, (float)point3.Y);

		public void QuadTo(Point point1, Point point2)
			=> bezierPath.QuadTo((float)point1.X, (float)point1.Y, (float)point2.X, (float)point2.Y);

		public void ArcTo(Rect circle, double startAngle, double sweepAngle)
			=> bezierPath.ArcTo(
				new CodeBrix.GraphicsCore.Skia.GfxRect((float)circle.Left, (float)circle.Top, (float)circle.Right, (float)circle.Bottom),
				(float)startAngle,
				(float)sweepAngle,
				false
			);

		public void Close() => bezierPath.Close();

		public object Snapshot() => bezierPath.Snapshot();
	}
}
