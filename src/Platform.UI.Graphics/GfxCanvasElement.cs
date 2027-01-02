#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// A <see cref="FrameworkElement"/> that draws directly on the window with Skia: derive from it, draw in
/// <see cref="RenderOverride"/> and call <see cref="Invalidate"/> when the picture changes.
/// </summary>
/// <remarks>This is only available on Skia-based targets.</remarks>
public abstract partial class GfxCanvasElement : FrameworkElement
{
	private GfxCanvasVisualBase? _canvasVisual;

	// The head's GPU device for the window this element was last painted in. The object is live (it reads the window's
	// renderer on every call), so it is resolved once per window and asked for its recorder each time.
	private IHeadGraphiteDevice? _graphiteDevice;
	private XamlRoot? _graphiteDeviceRoot;
	private bool _isRendering;

	// Whether the element is loaded and its class overrides OnGraphiteContextGoingAway, and the device it listens to then.
	// The device's event keeps the element alive, so it is let go when the element is unloaded.
	private bool _wantsDeviceNotice;
	private IHeadGraphiteDevice? _announcingDevice;

	/// <summary>
	/// Creates the element.
	/// </summary>
	/// <exception cref="PlatformNotSupportedException"><see cref="IsSupportedOnCurrentPlatform"/> is false.</exception>
	protected GfxCanvasElement()
	{
		if (!IsSupportedOnCurrentPlatform())
		{
			throw new PlatformNotSupportedException($"This platform does not support {nameof(GfxCanvasElement)}.");
		}
	}

	/// <summary>
	/// Whether the running platform can draw the element. True on every CodeBrix.Platform head once the application has
	/// started.
	/// </summary>
	/// <returns>True when the element can be created.</returns>
	public static bool IsSupportedOnCurrentPlatform() => GfxCanvasHost.IsSupported;

	/// <summary>
	/// The Graphite recorder of the frame being painted, or <see langword="null"/> when the window is drawn on the CPU
	/// (the software renderer). Read it inside <see cref="RenderOverride"/>; anywhere else it is
	/// <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use it to put images on the GPU the window is drawn with, for example with
	/// <c>GfxImage.ToTextureImage(recorder)</c> or <c>GfxImage.FromTexture(recorder, ...)</c>, and draw them on the canvas
	/// that <see cref="RenderOverride"/> receives. When it is <see langword="null"/>, draw ordinary (raster) images.
	/// </para>
	/// <para>
	/// The recorder CAN CHANGE: when the graphics device is lost, the window gets a new device and a new recorder, and
	/// it may also become <see langword="null"/> when the window falls back to the software renderer. GPU images made
	/// with the previous recorder cannot be drawn any more. Code that keeps GPU images from one frame to the next must
	/// remember the recorder it made them with, compare it with this property in every <see cref="RenderOverride"/>,
	/// and when it is a different one dispose those images and make them again.
	/// </para>
	/// <para>
	/// The framework owns the recorder: never dispose it, never take a recording from it (<c>Snap</c>), and use it only
	/// on the thread and for the duration of the <see cref="RenderOverride"/> call.
	/// </para>
	/// </remarks>
	protected GfxGpuRecorder? GraphiteRecorder => _isRendering ? ResolveGraphiteDevice()?.Recorder : null;

	/// <summary>
	/// The Graphite context of the graphics device the window is drawn with, or <see langword="null"/> when the window
	/// is drawn on the CPU (the software renderer). Read it inside <see cref="RenderOverride"/>; anywhere else it is
	/// <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It is for code that composes pictures of its own on the window's graphics device and then draws them on the canvas
	/// that <see cref="RenderOverride"/> receives: such code makes its own recorder with <c>CreateRecorder</c>, records,
	/// and inserts and submits its recording on this context. An image that only has to be put on the GPU needs
	/// <see cref="GraphiteRecorder"/> alone.
	/// </para>
	/// <para>
	/// The context CAN CHANGE, exactly as <see cref="GraphiteRecorder"/> does: when the graphics device is lost the
	/// window gets a new device and a new context, and it may become <see langword="null"/> when the window falls back
	/// to the software renderer. Nothing made with the previous context can be used any more. Code that keeps the
	/// context, or anything made with it, from one frame to the next must compare it with this property in every
	/// <see cref="RenderOverride"/>; when it is a different one, it must let go of the old one without calling it and
	/// make its recorders and images again. Code that uses the context on a thread of its own has to stop BEFORE the device
	/// goes: override <see cref="OnGraphiteContextGoingAway"/>.
	/// </para>
	/// <para>
	/// The framework owns the context and draws every window of the application with it: never dispose it, and use it
	/// only on the thread that calls <see cref="RenderOverride"/>. Work submitted on it shares the device with the
	/// window's own frames, so a submission that waits for the GPU (a synchronous one, or reading pixels back) holds up
	/// the user interface for as long as it waits.
	/// </para>
	/// </remarks>
	protected GfxGpuContext? GraphiteContext => _isRendering ? ResolveGraphiteDevice()?.GraphiteContext : null;

	/// <summary>
	/// The WebGPU device the window is drawn with, or <see langword="null"/> when the window is drawn on the CPU (the
	/// software renderer). Read it inside <see cref="RenderOverride"/>; anywhere else it is <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It is for code that brings textures to the window's device by itself, such as the frames of another renderer in
	/// the process: with the device's handles it makes or imports a WebGPU texture, and with
	/// <c>GfxImage.FromTexture</c> and <see cref="GraphiteRecorder"/> an image of it, which it draws on the canvas that
	/// <see cref="RenderOverride"/> receives. An element that only draws needs none of this.
	/// </para>
	/// <para>
	/// The device CAN CHANGE, together with <see cref="GraphiteContext"/>: when the graphics device is lost the window gets
	/// a new one, or none. The object returned here answers for the device the window has at that moment, so it can be the
	/// same object with other handles. Compare <see cref="GraphiteContext"/>, or the handle
	/// <see cref="IWebGpuDeviceSource.Device"/>, in every <see cref="RenderOverride"/>, never this object.
	/// </para>
	/// <para>
	/// The framework submits what <see cref="RenderOverride"/> drew after the call has returned. A texture that was drawn
	/// has to stay as it is until the next call, and WebGPU work that it needs has to be submitted to
	/// <see cref="IWebGpuDeviceSource.Queue"/> before the call returns.
	/// </para>
	/// <para>
	/// The framework owns the device and everything it hands out with it: never release or destroy any of it. The handles
	/// may be used from any thread, unlike the recorder and the context; code that does so stops before the device goes:
	/// override <see cref="OnGraphiteContextGoingAway"/>.
	/// </para>
	/// </remarks>
	protected IWebGpuDeviceSource? GraphicsDevice =>
		_isRendering && ResolveGraphiteDevice() is { IsAvailable: true } device ? device : null;

	/// <summary>
	/// Invalidates the element and triggers a redraw.
	/// </summary>
	public void Invalidate() => _canvasVisual?.Invalidate();

	/// <summary>
	/// The Skia drawing logic goes here.
	/// </summary>
	/// <param name="canvas">The GfxCanvas that should be drawn on.</param>
	/// <param name="area">The dimensions of the clipping area.</param>
	/// <remarks>
	/// When called, the <paramref name="canvas"/> is already set up such that the origin (0,0) is at the top-left of the clipping area.
	/// Drawing outside this area (i.e. outside the (0, 0, area.Width, area.Height) rectangle) will be clipped out.
	/// </remarks>
	protected abstract void RenderOverride(GfxCanvas canvas, Size area);

	/// <summary>
	/// Called before the graphics device the window is drawn with goes away, with the Graphite context of that device: after
	/// the device was lost, when the window changes to the software renderer because of that, and when the application ends.
	/// Override it to stop what uses the context outside <see cref="RenderOverride"/>, on a thread of its own above all.
	/// The base implementation does nothing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When the call returns, the framework disposes the context and gives up the device. A thread that still works with
	/// either then can end the process, so an override stops that work and WAITS until it has stopped. Code that uses the
	/// context, and what it made with it, inside <see cref="RenderOverride"/> only needs no override: it finds the
	/// different <see cref="GraphiteContext"/> at the next paint.
	/// </para>
	/// <para>
	/// It is called on the user interface thread, between two frames. During the call the context can still be used, and
	/// what was made with it can be disposed; work submitted to a device that is lost has no effect. An override does not
	/// draw, does not wait for the user interface thread or for anything but its own threads, and does not dispose the
	/// context. It may call <see cref="Invalidate"/>. <see cref="GraphiteContext"/>, <see cref="GraphiteRecorder"/> and
	/// <see cref="GraphicsDevice"/> are <see langword="null"/> during the call, as everywhere outside
	/// <see cref="RenderOverride"/>, and no later paint sees the objects of the device that went.
	/// </para>
	/// <para>
	/// After a loss the element may have been painted with the NEW device already, so compare
	/// <paramref name="context"/> with the context in use and let go only when they are the same. The same context can be
	/// announced more than once.
	/// </para>
	/// <para>
	/// Only a loaded element is called. One that leaves its window hears nothing after <see cref="FrameworkElement.Unloaded"/>
	/// and lets go there. An element whose window is drawn by the software renderer or on a frame buffer has no device to lose
	/// and is not called. An exception from an override is logged; the device goes all the same.
	/// </para>
	/// </remarks>
	/// <param name="context">The context that is going away.</param>
	protected virtual void OnGraphiteContextGoingAway(GfxGpuContext context)
	{
	}

	private protected override ContainerVisual CreateElementVisual() =>
		_canvasVisual = GfxCanvasHost.CreateVisual(this, Render);

	private protected override void OnLoaded()
	{
		base.OnLoaded();

		// Only a class that overrides the member asks for the device here: the question makes a window that was not drawn
		// yet choose its renderer, and nobody else needs the answer before the first paint.
		Action<GfxGpuContext> notice = OnGraphiteContextGoingAway;
		_wantsDeviceNotice = notice.Method.DeclaringType != typeof(GfxCanvasElement);
		if (_wantsDeviceNotice)
		{
			ResolveGraphiteDevice();
		}
	}

	private protected override void OnUnloaded()
	{
		_wantsDeviceNotice = false;
		ListenTo(null);

		base.OnUnloaded();
	}

	internal override bool IsViewHit() => true;

	private void Render(GfxCanvas canvas, Size area)
	{
		var wasRendering = _isRendering;
		_isRendering = true;
		try
		{
			RenderOverride(canvas, area);
		}
		finally
		{
			_isRendering = wasRendering;
		}
	}

	private IHeadGraphiteDevice? ResolveGraphiteDevice()
	{
		if (XamlRoot is not { } xamlRoot)
		{
			return null;
		}

		if (_graphiteDevice is null || !ReferenceEquals(_graphiteDeviceRoot, xamlRoot))
		{
			// "No device" is not remembered: only a found device is, so the answer stays right whenever it is asked.
			_graphiteDevice = ApiExtensibility.CreateInstance<IHeadGraphiteDevice>(xamlRoot, out var device) ? device : null;
			_graphiteDeviceRoot = xamlRoot;
		}

		if (_wantsDeviceNotice)
		{
			ListenTo(_graphiteDevice);
		}

		return _graphiteDevice;
	}

	private void ListenTo(IHeadGraphiteDevice? device)
	{
		if (ReferenceEquals(_announcingDevice, device))
		{
			return;
		}

		if (_announcingDevice is not null)
		{
			_announcingDevice.DeviceGoingAway -= OnDeviceGoingAway;
		}

		_announcingDevice = device;
		if (device is not null)
		{
			device.DeviceGoingAway += OnDeviceGoingAway;
		}
	}

	private void OnDeviceGoingAway(GfxGpuContext context)
	{
		// The head goes through the listeners it had when it began: another one may have unloaded this element meanwhile.
		if (_announcingDevice is not null)
		{
			OnGraphiteContextGoingAway(context);
		}
	}
}
