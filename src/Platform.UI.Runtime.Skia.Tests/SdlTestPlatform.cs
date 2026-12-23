using CodeBrix.Platform.UI.Runtime.Skia.Sdl;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// The least an SDL host needs of a head, for tests that open no window.
/// </summary>
internal sealed class SdlTestPlatform : ISdlPlatform
{
	public bool SupportsWindowPosition => true;

	public bool KeypadFollowsNumLock { get; init; } = true;

	public double WheelUnitsPerNotch => 120;

	public int HorizontalWheelSign => -1;

	public SdlVideoDriverChoice ChooseVideoDriver() => default;

	public void BeforeSdlInit()
	{
	}

	public void AfterSdlInit(string videoDriver)
	{
	}

	public void RegisterExtensions(SdlHost host)
	{
	}

	public object? NativeWindowFor(SdlWindow window) => null;

	public void ReportUnsupported(string api, string reason)
	{
	}

	public void SetCaptionButton(SdlWindow window, SdlCaptionButton button, bool enabled)
	{
	}

	public void SetBorderAndTitleBar(SdlWindow window, bool hasBorder, bool hasTitleBar)
	{
	}

	public uint NormalizeScanCode(ushort raw) => raw;
}
