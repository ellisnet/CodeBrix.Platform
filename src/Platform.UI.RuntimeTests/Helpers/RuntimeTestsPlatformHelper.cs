using System;
using System.Linq;

namespace Microsoft.VisualStudio.TestTools.UnitTesting;

internal static class RuntimeTestsPlatformHelper
{
	private static readonly Lazy<RuntimeTestPlatforms> _currentPlatform = new Lazy<RuntimeTestPlatforms>(GetCurrentPlatform);

	/// <summary>
	/// Returns the current runtime test platform.
	/// </summary>
	public static RuntimeTestPlatforms CurrentPlatform => _currentPlatform.Value;

	private static RuntimeTestPlatforms GetCurrentPlatform()
	{
		var values = Enum.GetValues<RuntimeTestPlatforms>();
		var currentPlatform = default(RuntimeTestPlatforms);
		var counter = 0;
		foreach (var value in values.Where(HasSingleFlag))
		{
			if (IsCurrentTarget(value))
			{
				currentPlatform |= value;
				counter++;
			}
		}

		if (counter == 0)
		{
			throw new InvalidOperationException("Unrecognized runtime platform.");
		}

		if (counter > 1)
		{
			throw new InvalidOperationException($"Multiple runtime platforms detected ({currentPlatform:g})");
		}

		return currentPlatform;
	}

	private static bool HasSingleFlag(RuntimeTestPlatforms value)
	{
		var numericValue = Convert.ToInt64(value);

		// Check if exactly one bit is set (i.e., power of two)
		return numericValue != 0 && (numericValue & (numericValue - 1)) == 0;
	}

	private static bool IsCurrentTarget(RuntimeTestPlatforms singlePlatform)
	{
		return singlePlatform switch
		{
			RuntimeTestPlatforms.NativeWinUI => IsWinUI(),
			RuntimeTestPlatforms.NativeWasm => IsNativeWasm(),
			RuntimeTestPlatforms.NativeAndroid => IsNativeAndroid(),
			RuntimeTestPlatforms.NativeIOS => IsNativeIOS(),
			RuntimeTestPlatforms.NativeMacCatalyst => IsNativeMacCatalyst(),
			RuntimeTestPlatforms.NativeTvOS => IsNativetvOS(),
			RuntimeTestPlatforms.SkiaWindows => IsSkia() && IsSkiaWindows(),
			RuntimeTestPlatforms.SkiaLinux => IsSkia() && IsSkiaLinux(),
			RuntimeTestPlatforms.SkiaMacOS => IsSkia() && IsSkiaMacOS(),
			RuntimeTestPlatforms.SkiaIslands => IsSkia() && IsSkiaIslands(),
			RuntimeTestPlatforms.SkiaWasm => IsSkia() && OperatingSystem.IsBrowser(),
			RuntimeTestPlatforms.SkiaAndroid => IsSkia() && OperatingSystem.IsAndroid(),
			RuntimeTestPlatforms.SkiaIOS => IsSkia() && OperatingSystem.IsIOS(),
			RuntimeTestPlatforms.SkiaTvOS => IsSkia() && OperatingSystem.IsTvOS(),
			RuntimeTestPlatforms.SkiaMacCatalyst => IsSkia() && OperatingSystem.IsMacCatalyst(),
			RuntimeTestPlatforms.SkiaFrameBuffer => IsSkia() && IsSkiaFrameBuffer(),
			_ => throw new ArgumentException(nameof(singlePlatform)),
		};
	}

	private static bool IsDesktopHostAssembly(string name)
#if __CODEBRIX_DESKTOP__
		=> Microsoft.UI.Xaml.Application.Current.Host?.GetType().Assembly.GetName().Name == name;
#else
		=> false;
#endif

	private static bool IsSkia() =>
#if __CODEBRIX_DESKTOP__
		true;
#else
		false;
#endif

	private static bool IsWinUI() =>
#if WINAPPSDK
		true;
#else
		false;
#endif

	private static bool IsSkiaWindows()
		=> IsDesktopHostAssembly("CodeBrix.Platform.UI.Runtime.Windows");

	private static bool IsSkiaLinux()
		=> IsDesktopHostAssembly("CodeBrix.Platform.UI.Runtime.Linux");

	private static bool IsSkiaFrameBuffer()
		=> IsDesktopHostAssembly("CodeBrix.Platform.UI.Runtime.Linux.FrameBuffer");

	private static bool IsSkiaMacOS()
		=> IsDesktopHostAssembly("CodeBrix.Platform.UI.Runtime.MacOS");

	private static bool IsSkiaBrowser()
		=> IsDesktopHostAssembly("CodeBrix.Platform.UI.Runtime.WebAssembly.Browser");

	private static bool IsSkiaIslands()
#if __CODEBRIX_DESKTOP__
		=> Microsoft.UI.Xaml.Application.Current.Host is null;
#else
		=> false;
#endif

	private static bool IsNativeWasm()
	{
#if false
		return true;
#else
		return false;
#endif
	}

	private static bool IsNativeAndroid()
	{
#if false
		return true;
#else
		return false;
#endif
	}

	private static bool IsNativeIOS()
	{
#if false
		return true;
#else
		return false;
#endif
	}

	private static bool IsNativetvOS()
	{
#if false
		return true;
#else
		return false;
#endif
	}

	private static bool IsNativeMacCatalyst()
	{
#if false
		return true;
#else
		return false;
#endif
	}
}
