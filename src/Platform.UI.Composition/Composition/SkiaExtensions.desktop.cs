#nullable enable

using CodeBrix.GraphicsCore.Skia;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Windows.Foundation;
using Windows.UI;

namespace Microsoft.UI.Composition
{
	public static class SkiaExtensions
	{
		private static readonly GfxColorFilter?[] _opacityToColorFilter = new GfxColorFilter?[256];

		public static GfxRect ToGfxRect(this Rect rect)
			=> new GfxRect((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

		public static Rect ToRect(this GfxRect rect)
			=> new Rect(x: (float)rect.Left, y: (float)rect.Top, width: (float)rect.Width, height: (float)rect.Height);

		public static Size ToSize(this GfxSize size)
			=> new Size(size.Width, size.Height);

		public static GfxColor ToGfxColor(this Color color)
			=> new GfxColor(red: color.R, green: color.G, blue: color.B, alpha: color.A);

		public static GfxColor ToGfxColor(this System.Drawing.Color color)
			=> new GfxColor(red: color.R, green: color.G, blue: color.B, alpha: color.A);

		public static GfxColor ToGfxColor(this Color color, double alphaMultiplier)
			=> new GfxColor(red: color.R, green: color.G, blue: color.B, alpha: (byte)(color.A * alphaMultiplier));

		public static GfxPoint ToGfxPoint(this Vector2 vector)
			=> new GfxPoint(vector.X, vector.Y);

		public static GfxMatrix44 ToGfxMatrix44(this Matrix4x4 m)
		{
			var ret = new GfxMatrix44();

			ret[0, 0] = m.M11;
			ret[1, 0] = m.M12;
			ret[2, 0] = m.M13;
			ret[3, 0] = m.M14;

			ret[0, 1] = m.M21;
			ret[1, 1] = m.M22;
			ret[2, 1] = m.M23;
			ret[3, 1] = m.M24;

			ret[0, 2] = m.M31;
			ret[1, 2] = m.M32;
			ret[2, 2] = m.M33;
			ret[3, 2] = m.M34;

			ret[0, 3] = m.M41;
			ret[1, 3] = m.M42;
			ret[2, 3] = m.M43;
			ret[3, 3] = m.M44;

			return ret;
		}

		public static GfxMatrix44 ToGfxMatrix44(this Matrix3x2 m)
		{
			var ret = new GfxMatrix44();

			ret[0, 0] = m.M11;
			ret[1, 0] = m.M12;
			ret[2, 0] = 0;
			ret[3, 0] = 0;

			ret[0, 1] = m.M21;
			ret[1, 1] = m.M22;
			ret[2, 1] = 0;
			ret[3, 1] = 0;

			ret[0, 2] = m.M31;
			ret[1, 2] = m.M32;
			ret[2, 2] = 1;
			ret[3, 2] = 0;

			ret[0, 3] = 0;
			ret[1, 3] = 0;
			ret[2, 3] = 0;
			ret[3, 3] = 1;

			return ret;
		}

		public static GfxMatrix ToGfxMatrix(this Matrix3x2 m)
		{
			var ret = GfxMatrix.Identity;

			ret.ScaleX = m.M11;
			ret.SkewY = m.M12;
			ret.SkewX = m.M21;
			ret.ScaleY = m.M22;
			ret.TransX = m.M31;
			ret.TransY = m.M32;

			return ret;
		}

		public static Matrix3x2 ToMatrix3x2(this Matrix4x4 m)
			=> new Matrix3x2(m.M11, m.M12, m.M21, m.M22, m.M41, m.M42);

		public static GfxMatrix ToGfxMatrix(this Matrix4x4 m)
			=> new(
				m.M11, m.M21, m.M41,
				m.M12, m.M22, m.M42,
				m.M14, m.M24, m.M44);

		public static Matrix4x4 ToMatrix4x4(this GfxMatrix m)
		{
			var vals = m.Values;
			return new(
				vals[0], vals[3], 0, vals[6],
				vals[1], vals[4], 0, vals[7],
				/* */ 0, /* */ 0, 1, /* */ 0,
				vals[2], vals[5], 0, vals[8]);
		}

		/// <summary>
		/// This is an alternative to the built-in GfxBitmap.FromImage.
		/// The problem with GfxBitmap.FromImage is that it ignores the color type of the input image, and
		/// uses GfxImageInfo.PlatformColorType.
		/// The code is the same as GfxBitmap.FromImage except for respecting color type.
		/// See https://github.com/mono/SkiaSharp/blob/7d7766532a4666f56944e65bee1c2158c320f09c/binding/Binding/SKBitmap.cs#L830-L843
		/// </summary>
		public static GfxBitmap ToGfxBitmap(this GfxImage image)
		{
			if (image == null)
			{
				throw new ArgumentNullException(nameof(image));
			}

			var info = new GfxImageInfo(image.Width, image.Height, image.ColorType, image.AlphaType);
			var bmp = new GfxBitmap(info);
			if (!image.ReadPixels(info, bmp.GetPixels(), info.RowBytes, 0, 0))
			{
				bmp.Dispose();
				bmp = null;
			}

			return bmp!;
		}

		internal static GfxColorFilter? ToColorFilter(this float opacity)
		{
			return opacity == 1.0f ?
			null :
			_opacityToColorFilter[(byte)(0xFF * opacity)] ??= GfxColorFilter.CreateBlendMode(new GfxColor(0xFF, 0xFF, 0xFF, (byte)(0xFF * opacity)), GfxBlendMode.Modulate);
		}
	}
}
