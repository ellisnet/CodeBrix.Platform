using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Graphics.Internal;

namespace CodeBrix.Platform.UI.Graphics.Contracts;

/// <summary>
/// The code behind one <see cref="WebGpuRenderView"/>, which each platform supplies: the view's GPU device, its frames,
/// and the way they reach the screen. The element, its properties, its events, the frame drivers and the paint are the
/// same on every platform and are in this assembly; everything that creates or uses a device is behind this contract.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registration.</b> A platform registers one builder with <c>ApiExtensibility</c>. The view asks for its provider
/// once, when it is constructed, with itself as the owner; the owner is the provider's
/// <see cref="IWebGpuRenderEngineHost"/>. The provider lives as long as the view: the two hand-off pointers and the frame
/// object have to exist, and stay the same, from the first moment. On a platform that registers none a view cannot be
/// created.
/// </para>
/// <para>
/// <b>Lifetime.</b> Creating a provider touches no GPU, and neither does <see cref="Attach"/>. The device is created by
/// the first frame opened after it, and is gone when <see cref="Detach"/> has returned (or when the frame another thread
/// still holds has ended). A view is attached and detached any number of times.
/// </para>
/// <para>
/// <b>The device</b> is either the provider's own, made from <see cref="DeviceOptions"/>, or the one the window is drawn
/// with (<see cref="IHeadGraphiteDevice"/>), which <see cref="Attach"/> tells it how to find. Which of the two, and which
/// <see cref="RenderPath"/> follows from it, is the provider's choice.
/// </para>
/// <para>
/// <b>Threads.</b> A frame belongs to the thread that opened it, from <see cref="OpenFrame"/> to
/// <see cref="EndFrame(bool)"/>, and only one thread has one at a time. The read-only state, the settings and
/// <see cref="SetPixelSize"/> may be used from any thread; <see cref="Attach"/>, <see cref="Detach"/> and
/// <see cref="FlushPendingFrame"/> are called on the user-interface thread.
/// </para>
/// <para>
/// <b>The sharing contracts.</b> The provider is the device source and the texture target the view passes on: null
/// handles without a device, and a null texture outside an open frame.
/// </para>
/// </remarks>
internal abstract unsafe class WebGpuRenderViewProvider : IWebGpuDeviceSource, IWebGpuTextureTarget
{
	// ------------------------------------------------------------------ state

	/// <summary>The one frame object, reused for every frame; never null, open only between OpenFrame and EndFrame.</summary>
	internal abstract WebGpuFrame Frame { get; }

	/// <summary>How frames reach the screen now; <see cref="WebGpuRenderPath.None"/> without a device.</summary>
	internal abstract WebGpuRenderPath RenderPath { get; }

	/// <summary>Whether a device exists (between <see cref="IWebGpuRenderEngineHost.OnDeviceReady"/> and
	/// <see cref="IWebGpuRenderEngineHost.OnDeviceLost"/>).</summary>
	internal abstract bool IsDeviceReady { get; }

	/// <summary>What the current device is (null without one). Set before OnDeviceReady, cleared after OnDeviceLost.</summary>
	internal abstract WebGpuDeviceInfo? DeviceInfo { get; }

	/// <summary>The pixel size the next frame renders at.</summary>
	internal abstract (int Width, int Height) PixelSize { get; }

	// ------------------------------------------------------------------ settings

	/// <summary>
	/// The options the view's OWN device is created with (null = the defaults). A change while the view owns a device
	/// replaces it at the next frame (OnDeviceLost, then OnDeviceReady).
	/// </summary>
	internal abstract WebGpuDeviceOptions? DeviceOptions { get; set; }

	/// <summary>
	/// True: never use the device the window is drawn with, nor any other direct path - always the view's own device and
	/// Readback. A change that makes a difference replaces the device at the next frame.
	/// </summary>
	internal abstract bool RequireOwnedDevice { get; set; }

	/// <summary>The colour every frame's texture is cleared to before the renderer draws (unpremultiplied).</summary>
	internal abstract GfxColor ClearColor { get; set; }

	/// <summary>The pixel size the next frame renders at; (0, 0) renders no frame. A new size is a new texture at the next frame.</summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	internal abstract void SetPixelSize(int width, int height);

	// ------------------------------------------------------------------ lifetime

	/// <summary>The view is loaded in a live tree: frames may run from now on. Creates nothing.</summary>
	/// <param name="gate">Whether the launch allows the view a device of its own.</param>
	/// <param name="headProbe">Returns the GPU device the window is drawn with, or null when the head shares none. Asked
	/// whenever a device is to be created, never kept from one device to the next; a provider that uses no such device never
	/// asks.</param>
	internal abstract void Attach(WebGpuDeviceGateDecision gate, Func<IHeadGraphiteDevice?>? headProbe);

	/// <summary>The view left the tree: no more frames; the device is released, after OnDeviceLost and ClearPresented.</summary>
	internal abstract void Detach();

	// ------------------------------------------------------------------ frames

	/// <summary>
	/// Opens a frame on the calling thread: creates or replaces the device when that is due, fills <see cref="Frame"/> and
	/// clears its texture. <see cref="WebGpuFrameOutcome.Rendered"/> means that it is open; anything else, that none is.
	/// </summary>
	/// <param name="wait">True to wait while another thread holds a frame; false to give up at once.</param>
	/// <returns>What happened.</returns>
	/// <exception cref="InvalidOperationException">This thread already holds an open frame.</exception>
	internal abstract WebGpuFrameOutcome OpenFrame(bool wait);

	/// <summary>Ends the frame this thread opened: validates and submits its commands and presents it.</summary>
	/// <param name="allowDeferredPresent">True when another frame is sure to follow, so a path that reads frames back may
	/// present this one during the next; false: it is presented before this returns.</param>
	/// <exception cref="InvalidOperationException">This thread holds no open frame.</exception>
	/// <exception cref="WebGpuValidationException">The frame's commands failed validation; nothing was submitted or
	/// presented (the previous picture stays).</exception>
	internal abstract void EndFrame(bool allowDeferredPresent);

	/// <summary>Ends the frame this thread opened and presents it before returning: the public EndFrame, native modules.</summary>
	/// <exception cref="InvalidOperationException">This thread holds no open frame.</exception>
	/// <exception cref="WebGpuValidationException">The frame's commands failed validation; nothing was submitted or
	/// presented (the previous picture stays).</exception>
	internal void EndFrame() => EndFrame(allowDeferredPresent: false);

	/// <summary>
	/// Presents the frame a deferred <see cref="EndFrame(bool)"/> left pending, if any: the view stopped ticking (another
	/// driver, paused, unloaded). Never waits for a frame another thread holds.
	/// </summary>
	/// <returns>True when it ran (there may have been nothing to present); false when a frame was open.</returns>
	internal abstract bool FlushPendingFrame();

	/// <summary>
	/// Whether one frame should be run because the device is gone. The frame opened next then replaces the device BEFORE it
	/// renders. Asked at every paint under the OnDemand driver, whose next frame may otherwise never come. A device lost
	/// again before a frame was finished on it does not ask for another.
	/// </summary>
	/// <returns>True when a frame should be requested (again true until that frame is opened).</returns>
	internal abstract bool TryRequestFrameAfterLoss();

	// ------------------------------------------------------------------ native-module hand-offs

	/// <summary>The view hand-off: native memory, the same address for the provider's lifetime.</summary>
	internal abstract WebGpuRenderViewHandoff* ViewHandoff { get; }

	/// <summary>The device hand-off inside <see cref="ViewHandoff"/>, refilled whenever the device changes.</summary>
	internal abstract CodebrixDeviceHandoff* DeviceHandoff { get; }

	/// <summary>The frame hand-off, refilled by every opened frame.</summary>
	internal abstract CodebrixFrameHandoff* FrameHandoff { get; }

	// ------------------------------------------------------------------ IWebGpuDeviceSource

	/// <inheritdoc/>
	public abstract Instance Instance { get; }

	/// <inheritdoc/>
	public abstract Adapter Adapter { get; }

	/// <inheritdoc/>
	public abstract Device Device { get; }

	/// <inheritdoc/>
	public abstract Queue Queue { get; }

	/// <inheritdoc/>
	public abstract BackendType Backend { get; }

	/// <inheritdoc/>
	public abstract bool HasUncapturedErrorHandler { get; }

	// ------------------------------------------------------------------ IWebGpuTextureTarget

	/// <inheritdoc/>
	public abstract Texture Texture { get; }

	/// <inheritdoc/>
	public abstract TextureView TextureView { get; }

	/// <summary>The format every frame renders in, on every render path. Known without a device.</summary>
	public abstract TextureFormat Format { get; }

	/// <inheritdoc/>
	public abstract int Width { get; }

	/// <inheritdoc/>
	public abstract int Height { get; }

	/// <inheritdoc/>
	public abstract int SampleCount { get; }

	/// <inheritdoc/>
	public abstract TextureUsage Usage { get; }

	/// <inheritdoc/>
	public abstract bool IsInWebGpuPass { get; }

	/// <summary>Hands out the OPEN frame's encoder to a library that drives the pass protocol itself.</summary>
	/// <returns>The frame's encoder, or a null encoder when this thread has no open frame.</returns>
	/// <exception cref="InvalidOperationException">The pass was already handed out in this frame.</exception>
	public abstract CommandEncoder BeginWebGpuPass();

	/// <summary>Closes the pass <see cref="BeginWebGpuPass"/> handed out; the commands are submitted when the frame ends.</summary>
	/// <exception cref="InvalidOperationException">No pass was handed out.</exception>
	public abstract void EndWebGpuPass();
}
