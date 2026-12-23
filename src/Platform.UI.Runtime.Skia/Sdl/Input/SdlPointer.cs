using System.Runtime.CompilerServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Sdl3;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.UI.Core;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The pointers of one window. This part holds what every kind of pointer shares; each kind has a part of its own.
/// </summary>
internal sealed partial class SdlPointer : ICodeBrixCorePointerInputSource, ICodeBrixRelativePointerSource
{
	private readonly SdlWindow _window;

	/// <summary>Creates the pointer source of a window. Called by the framework's input manager.</summary>
	/// <param name="host">The window.</param>
	internal SdlPointer(IXamlRootHost host)
	{
		if (host is not SdlWindow window)
		{
			throw new ArgumentException($"{nameof(host)} must be an {nameof(SdlWindow)}.", nameof(host));
		}

		_window = window;
		window.SetPointer(this);
	}

#pragma warning disable CS0067 // Never raised: capture is the framework's own.
	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerCaptureLost;
#pragma warning restore CS0067

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerCancelled;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerEntered;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerExited;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerMoved;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerPressed;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerReleased;

	/// <inheritdoc />
	public event TypedEventHandler<object, PointerEventArgs>? PointerWheelChanged;

	// SDL itself keeps the mouse on the window while a button is held; capture between elements is the framework's.
	/// <inheritdoc />
	public bool HasCapture => false;

	/// <inheritdoc />
	public Point PointerPosition => _mousePosition;

	/// <inheritdoc />
	public void SetPointerCapture() => LogNotNeeded();

	/// <inheritdoc />
	public void SetPointerCapture(PointerIdentifier pointer) => LogNotNeeded();

	/// <inheritdoc />
	public void ReleasePointerCapture() => LogNotNeeded();

	/// <inheritdoc />
	public void ReleasePointerCapture(PointerIdentifier pointer) => LogNotNeeded();

	private void LogNotNeeded([CallerMemberName] string member = "")
		=> this.LogDebug()?.Debug($"{member} does nothing on this head.");
}
