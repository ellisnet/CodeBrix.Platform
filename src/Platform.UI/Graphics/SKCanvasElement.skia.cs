#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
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
public abstract partial class SKCanvasElement : FrameworkElement
{
	private SKCanvasVisualBase? _canvasVisual;

	// The head's GPU device for the window this element was last painted in. The object is live (it reads the window's
	// renderer on every call), so it is resolved once per window and asked for its recorder each time.
	private IHeadGraphiteDevice? _graphiteDevice;
	private XamlRoot? _graphiteDeviceRoot;
	private bool _isRendering;

	/// <summary>
	/// Creates the element.
	/// </summary>
	/// <exception cref="PlatformNotSupportedException"><see cref="IsSupportedOnCurrentPlatform"/> is false.</exception>
	protected SKCanvasElement()
	{
		if (!IsSupportedOnCurrentPlatform())
		{
			throw new PlatformNotSupportedException($"This platform does not support {nameof(SKCanvasElement)}.");
		}
	}

	/// <summary>
	/// Whether the running platform can draw the element. True on every CodeBrix.Platform head once the application has
	/// started.
	/// </summary>
	/// <returns>True when the element can be created.</returns>
	public static bool IsSupportedOnCurrentPlatform() => SKCanvasHost.IsSupported;

	/// <summary>
	/// The Graphite recorder of the frame being painted, or <see langword="null"/> when the window is drawn on the CPU
	/// (the software renderer). Read it inside <see cref="RenderOverride"/>; anywhere else it is
	/// <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use it to put images on the GPU the window is drawn with, for example with
	/// <c>SKImage.ToTextureImage(recorder)</c> or <c>SKImage.FromTexture(recorder, ...)</c>, and draw them on the canvas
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
	protected SKGraphiteRecorder? GraphiteRecorder => _isRendering ? ResolveGraphiteDevice()?.Recorder : null;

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
	/// make its recorders and images again.
	/// </para>
	/// <para>
	/// The framework owns the context and draws every window of the application with it: never dispose it, and use it
	/// only on the thread that calls <see cref="RenderOverride"/>. Work submitted on it shares the device with the
	/// window's own frames, so a submission that waits for the GPU (a synchronous one, or reading pixels back) holds up
	/// the user interface for as long as it waits.
	/// </para>
	/// </remarks>
	protected SKGraphiteContext? GraphiteContext => _isRendering ? ResolveGraphiteDevice()?.GraphiteContext : null;

	/// <summary>
	/// Invalidates the element and triggers a redraw.
	/// </summary>
	public void Invalidate() => _canvasVisual?.Invalidate();

	/// <summary>
	/// The Skia drawing logic goes here.
	/// </summary>
	/// <param name="canvas">The SKCanvas that should be drawn on.</param>
	/// <param name="area">The dimensions of the clipping area.</param>
	/// <remarks>
	/// When called, the <paramref name="canvas"/> is already set up such that the origin (0,0) is at the top-left of the clipping area.
	/// Drawing outside this area (i.e. outside the (0, 0, area.Width, area.Height) rectangle) will be clipped out.
	/// </remarks>
	protected abstract void RenderOverride(SKCanvas canvas, Size area);

	private protected override ContainerVisual CreateElementVisual() =>
		_canvasVisual = SKCanvasHost.CreateVisual(this, Render);

	internal override bool IsViewHit() => true;

	private void Render(SKCanvas canvas, Size area)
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

		return _graphiteDevice;
	}
}
