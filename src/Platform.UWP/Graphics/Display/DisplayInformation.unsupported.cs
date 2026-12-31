using CodeBrix.Platform;
using CodeBrix.Platform.Extensions;
using System;

namespace Windows.Graphics.Display
{
	public partial class DisplayInformation
	{
#if IS_UNIT_TESTS || __CROSSRUNTIME__
		/// <summary>
		//// Gets the native orientation of the display monitor, 
		///  which is typically the orientation where the buttons
		///  on the device match the orientation of the monitor.
		/// </summary>
		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public DisplayOrientations NativeOrientation { get; private set; } = DisplayOrientations.None;
#endif

#if IS_UNIT_TESTS || __CROSSRUNTIME__
		/// <summary>
		/// Gets the raw dots per inch (DPI) along the x axis of the display monitor.
		/// </summary>
		/// <remarks>
		/// As per <see href="https://docs.microsoft.com/en-us/uwp/api/windows.graphics.display.displayinformation.rawdpix#remarks">Docs</see> 
		/// defaults to 0 if not set
		/// </remarks>
		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public float RawDpiX { get; private set; } = 0;

		/// <summary>
		/// Gets the raw dots per inch (DPI) along the y axis of the display monitor.
		/// </summary>
		/// <remarks>
		/// As per <see href="https://docs.microsoft.com/en-us/uwp/api/windows.graphics.display.displayinformation.rawdpiy#remarks">Docs</see> 
		/// defaults to 0 if not set
		/// </remarks>
		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public float RawDpiY { get; private set; } = 0;
#endif

#if IS_UNIT_TESTS || __NETSTD_REFERENCE__
		/// <summary>
		/// Diagonal size of the display in inches.
		/// </summary>
		/// <remarks>
		/// As per <see href="https://docs.microsoft.com/en-us/uwp/api/windows.graphics.display.displayinformation.diagonalsizeininches#property-value">Docs</see> 
		/// defaults to null if not set
		/// </remarks>
		[global::CodeBrix.Platform.NotImplemented("IS_UNIT_TESTS", "__NETSTD_REFERENCE__")]
		public double? DiagonalSizeInInches { get; private set; }
#endif

#if IS_UNIT_TESTS || __NETSTD_REFERENCE__
		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public DisplayOrientations CurrentOrientation => DisplayOrientations.None;

		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public uint ScreenHeightInRawPixels => 0;

		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public uint ScreenWidthInRawPixels => 0;

		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public double RawPixelsPerViewPixel => 0;

		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public float LogicalDpi => BaseDpi;

		[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
		public ResolutionScale ResolutionScale => Display.ResolutionScale.Invalid;
#endif
	}
}
