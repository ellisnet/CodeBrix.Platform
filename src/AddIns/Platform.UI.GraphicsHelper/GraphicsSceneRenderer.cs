using System;
using CodeBrix.GraphicsCore.Graphics3D;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// The base of a renderer that draws into a <see cref="WebGpuRenderView"/> with CodeBrix.GraphicsCore.Graphics3D. It shares the
/// view's device with a <see cref="GraphicsContext"/>, keeps a depth texture at the view's size, opens a frame of the library
/// over the view's frame and submits it, and starts again when the device is replaced. A subclass creates its resources in
/// <see cref="OnLoad"/>, draws in <see cref="OnDraw"/> and forgets them in <see cref="OnUnload"/>.
/// </summary>
/// <remarks>
/// <para>
/// Set it as the view's <see cref="WebGpuRenderView.Renderer"/> BEFORE the view is loaded: the view hands out its device once,
/// when it creates it. One renderer serves one view.
/// </para>
/// <para>
/// The methods run on the thread that runs the view's frames - the user-interface thread, unless the view's driver is
/// Manual - except <see cref="OnOverlay"/>, which runs while the window is painted.
/// </para>
/// </remarks>
public abstract class GraphicsSceneRenderer : IWebGpuRenderer
{
	private IWebGpuTextureTarget _target;
	private volatile WebGpuRenderView _view;
	private volatile bool _isLoaded;

	/// <summary>Creates the renderer. Nothing touches the GPU until the view has a device.</summary>
	protected GraphicsSceneRenderer()
	{
	}

	/// <summary>Whether the renderer has a device: true from <see cref="OnLoad"/> until <see cref="OnUnload"/> has returned.</summary>
	public bool IsLoaded => _isLoaded;

	/// <summary>
	/// The view's device as the library's context; <see langword="null"/> while the renderer is not loaded. The base class owns
	/// it: do not dispose it. Everything created with it is released with it, after <see cref="OnUnload"/>.
	/// </summary>
	protected GraphicsContext Graphics { get; private set; }

	/// <summary>
	/// The depth texture of the frame, always the frame's size and already attached to it; <see langword="null"/> until the
	/// first frame. A new size is a new texture.
	/// </summary>
	protected GpuTexture DepthTexture { get; private set; }

	/// <summary>
	/// The view has a device: create pipelines and load assets. Called again, with a new context, after the device was
	/// replaced. The base implementation does nothing.
	/// </summary>
	/// <param name="graphics">The context, the same as <see cref="Graphics"/>.</param>
	protected virtual void OnLoad(GraphicsContext graphics)
	{
	}

	/// <summary>
	/// Draws one frame. Open a pass with <c>frame.BeginRenderPass(null)</c> to keep the view's clear colour, or with a colour to
	/// clear to that; the depth texture is attached. The frame is submitted when the method returns.
	/// </summary>
	/// <param name="frame">The open frame, over the view's texture.</param>
	/// <param name="deltaSeconds">The seconds since the previous frame; 0 for the first frame on a device.</param>
	protected abstract void OnDraw(GraphicsFrame frame, float deltaSeconds);

	/// <summary>
	/// Draws with Skia over the frame, in the view's effective pixels. It runs while the window is painted, which need not be the
	/// frame's thread: never use <see cref="Graphics"/> here. The base implementation does nothing.
	/// </summary>
	/// <param name="canvas">The canvas, clipped to the view.</param>
	/// <param name="size">The view's size in effective pixels.</param>
	protected virtual void OnOverlay(GfxCanvas canvas, GfxSize size)
	{
	}

	/// <summary>
	/// The device is gone, or there never was one: forget what <see cref="OnLoad"/> made. <see cref="Graphics"/> is still there
	/// during the call if the renderer was loaded, and <see langword="null"/> if the machine has no device. The base
	/// implementation does nothing.
	/// </summary>
	/// <param name="reason">Why, in the view's words.</param>
	protected virtual void OnUnload(string reason)
	{
	}

	/// <summary>Asks for one more frame of a view whose driver is OnDemand. Any thread.</summary>
	private protected void RequestFrame() => _view?.Invalidate();

	/// <inheritdoc/>
	void IWebGpuRenderer.OnDeviceReady(IWebGpuDeviceSource device)
	{
		ArgumentNullException.ThrowIfNull(device);
		if (_isLoaded)
		{
			Unload("The renderer was given another device.");
		}

		// The view passes itself (IWebGpuRenderer.OnDeviceReady), and it is the texture target of its frames too.
		_target = device as IWebGpuTextureTarget
			?? throw new InvalidOperationException($"The device source {device.GetType()} is not an {nameof(IWebGpuTextureTarget)}: a {nameof(GraphicsSceneRenderer)} is made for a {nameof(WebGpuRenderView)}.");
		_view = device as WebGpuRenderView;
		Graphics = GraphicsContext.Wrap(device);
		_isLoaded = true;
		try
		{
			OnLoad(Graphics);
		}
		catch
		{
			// A renderer that did not load is not drawn. The view reports the exception; what OnLoad made goes with the context.
			ReleaseContext();
			throw;
		}
	}

	/// <inheritdoc/>
	void IWebGpuRenderer.OnRender(WebGpuFrame frame)
	{
		ArgumentNullException.ThrowIfNull(frame);
		if (!_isLoaded)
		{
			return;
		}

		if (DepthTexture is null || DepthTexture.Width != frame.Width || DepthTexture.Height != frame.Height)
		{
			DepthTexture?.Dispose();
			DepthTexture = null;
			DepthTexture = Graphics.CreateDepthTexture(frame.Width, frame.Height);
		}

		using var graphicsFrame = Graphics.BeginFrame(_target, DepthTexture);
		OnDraw(graphicsFrame, (float)Math.Max(0, frame.DeltaSeconds));
		if (!graphicsFrame.IsSubmitted)
		{
			graphicsFrame.Submit();
		}
	}

	/// <inheritdoc/>
	void IWebGpuRenderer.OnOverlay(GfxCanvas canvas, GfxSize size) => OnOverlay(canvas, size);

	/// <inheritdoc/>
	void IWebGpuRenderer.OnDeviceLost(string reason) => Unload(reason);

	private void Unload(string reason)
	{
		try
		{
			OnUnload(reason);
		}
		finally
		{
			ReleaseContext();
		}
	}

	private void ReleaseContext()
	{
		_isLoaded = false;
		var graphics = Graphics;
		Graphics = null;
		DepthTexture = null;
		_target = null;
		_view = null;

		// Releases every resource made with it that is still alive, then its own references to the view's device.
		graphics?.Dispose();
	}
}
