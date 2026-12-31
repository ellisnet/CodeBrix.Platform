#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using Windows.Graphics;

namespace Microsoft.UI.Composition
{
	internal class SkiaGeometrySource2D : IGeometrySource2D, IDisposable
	{
		private readonly GfxPath _geometry;

		public SkiaGeometrySource2D(GfxPath source)
		{
			_geometry = source ?? throw new ArgumentNullException(nameof(source));
		}

		#region GfxPath read-only passthrough methods

		public SkiaGeometrySource2D Transform(GfxMatrix matrix)
		{
			var path = new GfxPath();
			_geometry.Transform(matrix, path);
			return new SkiaGeometrySource2D(path);
		}

		public GfxRect Bounds => _geometry.Bounds;
		public GfxRect TightBounds => _geometry.TightBounds;

		public void CanvasDrawPath(GfxCanvas canvas, GfxPaint paint) => canvas.DrawPath(_geometry, paint);

		public void CanvasClipPath(GfxCanvas canvas, GfxClipOperation operation = GfxClipOperation.Intersect, bool antialias = false) => canvas.ClipPath(_geometry, operation, antialias);

		public bool GetFillPath(GfxPaint paint, GfxPathBuilder dst) => paint.GetFillPath(_geometry, dst);

		public bool Contains(float x, float y) => _geometry.Contains(x, y);

		public SkiaGeometrySource2D Op(SkiaGeometrySource2D other, GfxPathOp op) => new(_geometry.Op(other._geometry, op));

		#endregion

		/// <remarks>
		/// DO NOT MODIFY THIS GfxPath. CREATE A NEW SkiaGeometrySource2D INSTEAD.
		/// This can lead to nasty invalidation bugs where the GfxPath changes without notifying anyone.
		/// </remarks>
		public GfxPath Geometry => _geometry;

		public void Dispose() => _geometry.Dispose();
	}
}
