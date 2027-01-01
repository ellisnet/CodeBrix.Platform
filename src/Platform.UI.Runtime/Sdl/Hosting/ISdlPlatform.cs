using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Sdl3;
using Windows.Graphics;
using Windows.System;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// What a head supplies to the shared SDL host: everything that differs between operating systems (or between the video
/// drivers of one) and that SDL has no call for. Nothing under <c>Sdl/</c> tests the operating system for behaviour
/// that belongs to a head; it asks this interface.
/// </summary>
/// <remarks>All members are called on the UI thread, which is the process's main thread.</remarks>
internal interface ISdlPlatform
{
	/// <summary>Chooses SDL's video driver. Called once, before SDL's video starts.</summary>
	/// <returns>The driver and the reason for it.</returns>
	SdlVideoDriverChoice ChooseVideoDriver();

	/// <summary>Per-OS work before <c>SDL_Init</c>: hints of this OS, OLE, the application's name.</summary>
	void BeforeSdlInit();

	/// <summary>Per-OS work right after SDL's video started.</summary>
	/// <param name="videoDriver">The driver SDL runs on.</param>
	void AfterSdlInit(string videoDriver);

	/// <summary>Registers the extensions this OS implements itself. Called once, before the application starts.</summary>
	/// <param name="host">The host.</param>
	void RegisterExtensions(SdlHost host);

	/// <summary>
	/// Whether the clipboard goes through SDL. A head that registers a clipboard of its own says no.
	/// </summary>
	bool UsesSdlClipboard => true;

	/// <summary>Window flags this OS needs on top of the shared ones.</summary>
	/// <param name="gpu">Whether the window will be drawn by a GPU renderer.</param>
	/// <returns>The flags.</returns>
	SDL_WindowFlags ExtraWindowFlags(bool gpu) => 0;

	/// <summary>Called when a window's SDL window exists and is registered, before it is shown.</summary>
	/// <param name="window">The window.</param>
	void OnWindowCreated(SdlWindow window) { }

	/// <summary>Called just before a window's SDL window is destroyed.</summary>
	/// <param name="window">The window.</param>
	void OnWindowDestroying(SdlWindow window) { }

	/// <summary>The object an application gets from <c>Window.GetNativeWindow()</c>.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The native window object.</returns>
	object? NativeWindowFor(SdlWindow window);

	/// <summary>Whether the windowing system lets an application read and set where a window is.</summary>
	bool SupportsWindowPosition { get; }

	/// <summary>
	/// Whether a minimised window can be brought back without activating it. Wayland has no request for that: the only way
	/// back an application has is to ask for the activation of the window. A head that can only sometimes says yes, and
	/// asks for the activation in <see cref="RestoreMinimized"/> when it must.
	/// </summary>
	bool CanRestoreWithoutActivation => true;

	/// <summary>
	/// Brings a minimised window back. SDL does it; a head adds what its window system needs beyond that.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>False when SDL reports an error.</returns>
	unsafe bool RestoreMinimized(SdlWindow window) => SDL3.SDL_RestoreWindow(window.Handle);

	/// <summary>
	/// Reports that the windowing system cannot do what the application asked. The head decides how loud that is (a
	/// permanent platform difference is one warning per process).
	/// </summary>
	/// <param name="api">The public API, for example <c>AppWindow.Move</c>.</param>
	/// <param name="reason">Why it has no effect.</param>
	void ReportUnsupported(string api, string reason);

	/// <summary>
	/// Extends the window's content into the title bar, where this OS does that.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <param name="extend">Whether to extend.</param>
	/// <returns>True when the head did it; false when the system's decorations stay.</returns>
	bool TryExtendContentIntoTitleBar(SdlWindow window, bool extend) => false;

	/// <summary>
	/// Lets or forbids the user to change the window's size, where SDL's own way does more than that. (On Windows SDL also
	/// takes the maximise button away and refuses to maximise such a window.)
	/// </summary>
	/// <param name="window">The window.</param>
	/// <param name="isResizable">Whether the user can change the size.</param>
	/// <returns>True when the head did it; false to leave it to SDL.</returns>
	bool TrySetResizable(SdlWindow window, bool isResizable) => false;

	/// <summary>Enables or disables the minimise or maximise button of the window's frame.</summary>
	/// <param name="window">The window.</param>
	/// <param name="button">The button.</param>
	/// <param name="enabled">Whether the button works.</param>
	void SetCaptionButton(SdlWindow window, SdlCaptionButton button, bool enabled);

	/// <summary>Shows or hides the window's border and title bar.</summary>
	/// <param name="window">The window.</param>
	/// <param name="hasBorder">Whether the window has a border.</param>
	/// <param name="hasTitleBar">Whether the window has a title bar.</param>
	void SetBorderAndTitleBar(SdlWindow window, bool hasBorder, bool hasTitleBar);

	/// <summary>
	/// The part of a launch size that is the window's frame, in SDL window coordinates: zero where a launch size means
	/// the client area.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The frame to subtract.</returns>
	SizeInt32 LaunchSizeFrame(SdlWindow window) => default;

	/// <summary>
	/// The part of a size limit that is the window's frame, in SDL window coordinates: zero where a limit means the
	/// client area.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The frame to subtract.</returns>
	SizeInt32 SizeLimitFrame(SdlWindow window) => default;

	/// <summary>
	/// Gives the head the clip path of the native elements hosted in the frame that was just presented, in raw pixels.
	/// A head that hosts none leaves this alone.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <param name="clip">The clip path. It belongs to the framework.</param>
	void ApplyNativeElementClip(SdlWindow window, GfxPath clip) { }

	/// <summary>
	/// The X11 connection a GPU renderer makes a window's surface with. It must not be SDL's own: the graphics driver
	/// reads the connection it is given on a thread of its own, and would take the message that wakes SDL. It stays open
	/// until the process ends.
	/// </summary>
	/// <param name="window">The window. The X server knows it when this returns.</param>
	/// <returns>The <c>Display*</c>, or zero when there is none.</returns>
	IntPtr GetX11SurfaceDisplay(SdlWindow window) => IntPtr.Zero;

	/// <summary>
	/// The Metal layer a GPU renderer draws a window's frames into, made on the first call. Zero where a surface is made
	/// from the window's own handle.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The <c>CAMetalLayer</c>, or zero.</returns>
	IntPtr GetMetalLayer(SdlWindow window) => IntPtr.Zero;

	/// <summary>
	/// Destroys what <see cref="GetMetalLayer"/> made. A renderer that asked for the layer calls this when it is disposed,
	/// after it released its surface and before the SDL window is destroyed or gets another renderer.
	/// </summary>
	/// <param name="window">The window.</param>
	void ReleaseMetalLayer(SdlWindow window) { }

	/// <summary>
	/// Lets the head see a key press, or text no key press belongs to, before the framework does.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <param name="key">The key, or <see cref="VirtualKey.None"/> for text.</param>
	/// <param name="modifiers">The modifiers.</param>
	/// <returns>
	/// True when something of the operating system's own took it already (a menu's shortcut, a hosted native view that has
	/// the keyboard): the framework is not told of it then.
	/// </returns>
	bool PreviewKeyDown(SdlWindow window, VirtualKey key, VirtualKeyModifiers modifiers) => false;

	/// <summary>Per-OS work before each pass of the main loop.</summary>
	/// <returns>A value for <see cref="EndIterate"/>.</returns>
	IntPtr BeginIterate() => IntPtr.Zero;

	/// <summary>Per-OS work after each pass of the main loop.</summary>
	/// <param name="token">What the matching <see cref="BeginIterate"/> returned.</param>
	void EndIterate(IntPtr token) { }

	/// <summary>Converts SDL's raw scan code to the one this OS's applications (and the web view) expect.</summary>
	/// <param name="raw">The <c>raw</c> member of SDL's keyboard event.</param>
	/// <returns>The value for <c>CorePhysicalKeyStatus.ScanCode</c>.</returns>
	uint NormalizeScanCode(ushort raw);

	/// <summary>
	/// Whether the keypad's digit keys become navigation keys while Num Lock is off. False on a system without Num Lock.
	/// </summary>
	bool KeypadFollowsNumLock { get; }

	/// <summary>The <c>MouseWheelDelta</c> of one wheel notch.</summary>
	double WheelUnitsPerNotch { get; }

	/// <summary>1 when scrolling right is a positive horizontal wheel delta, -1 when it is negative.</summary>
	int HorizontalWheelSign { get; }
}

/// <summary>The buttons of a window's frame that an application can switch off.</summary>
internal enum SdlCaptionButton
{
	/// <summary>The minimise button.</summary>
	Minimize,

	/// <summary>The maximise button.</summary>
	Maximize,
}
