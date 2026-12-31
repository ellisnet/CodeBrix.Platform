using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Graphics.Contracts;

/// <summary>
/// What a view's engine (its <see cref="WebGpuRenderViewProvider"/>) tells its owner: the <see cref="WebGpuRenderView"/>,
/// or a test double. Every callback runs on the thread that caused it - the frame's thread, or the user-interface thread
/// for <see cref="WebGpuRenderViewProvider.Detach"/> - with the engine's frame gate held (except
/// <see cref="OnDeviceGone"/>).
/// </summary>
internal interface IWebGpuRenderEngineHost
{
	/// <summary>A device was created: raise the renderer's and the event's DeviceReady.</summary>
	void OnDeviceReady();

	/// <summary>The device is gone (or never came): raise DeviceLost. Called BEFORE the device is released.</summary>
	/// <param name="reason">Why.</param>
	void OnDeviceLost(string reason);

	/// <summary>The render path changed.</summary>
	/// <param name="oldPath">The previous path.</param>
	/// <param name="newPath">The new path.</param>
	void OnRenderPathChanged(WebGpuRenderPath oldPath, WebGpuRenderPath newPath);

	/// <summary>A finished frame's picture: show it (ownership transfers).</summary>
	/// <param name="frame">The picture.</param>
	void Present(GfxImage frame);

	/// <summary>
	/// A direct render path published a GPU-resident frame: show what <paramref name="source"/> holds from now on
	/// (until the next present or clear). Called on the frame's thread after every published frame.
	/// </summary>
	/// <param name="source">The direct path's frame source.</param>
	void PresentDirect(IWebGpuDirectFrameSource source);

	/// <summary>
	/// A finished frame went to a native window surface under the element (<see cref="WebGpuRenderPath.DirectSurface"/>),
	/// which the operating system shows by itself: nothing to draw, but the overlay above it follows the frame. Called on
	/// the frame's thread after every such frame.
	/// </summary>
	void PresentSurfaceFrame();

	/// <summary>Drop the picture on screen - before the bitmaps behind it are released.</summary>
	void ClearPresented();

	/// <summary>
	/// The view's own device was lost just now. The one callback outside the frame gate: on any thread, while WebGPU holds
	/// locks of its own, so it only asks for a paint (which asks
	/// <see cref="WebGpuRenderViewProvider.TryRequestFrameAfterLoss"/>).
	/// </summary>
	void OnDeviceGone();
}
