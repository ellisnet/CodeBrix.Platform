using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>The two calls of the Objective-C runtime that <c>@autoreleasepool</c> stands for.</summary>
internal static partial class NativeObjC
{
	private const string Library = "/usr/lib/libobjc.A.dylib";

	[LibraryImport(Library)]
	internal static partial IntPtr objc_autoreleasePoolPush();

	[LibraryImport(Library)]
	internal static partial void objc_autoreleasePoolPop(IntPtr pool);
}
