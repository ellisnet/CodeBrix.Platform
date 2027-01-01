using System;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Graphics.Contracts;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// One render path's GPU side, as the render engine drives it: the device the view's frames run on, the target the
/// next frame renders into, and how a finished frame reaches the surface. <see cref="WebGpuReadbackPresenter"/> is the
/// default (its own device, one readback per frame); <see cref="WebGpuSharedDevicePresenter"/> runs on the head's own
/// GPU device and hands the surface GPU-resident frames.
/// </summary>
/// <remarks>
/// Every member runs on the thread that holds the view's frame gate (one at a time, never concurrently), except
/// where a derived class says otherwise.
/// </remarks>
internal abstract class WebGpuPresenter : IDisposable
{
	/// <summary>
	/// The texture format every render path renders in: BGRA, which is what the Readback bitmaps hold and what the
	/// heads' own surfaces use - so pipelines a renderer made for one path are valid on every other.
	/// </summary>
	internal const TextureFormat Format = TextureFormat.BGRA8Unorm;

	/// <summary>The render path this presenter implements.</summary>
	internal abstract WebGpuRenderPath Path { get; }

	/// <summary>The device the view's frames run on.</summary>
	internal abstract WebGpuViewDevice Device { get; }

	/// <summary>The target the open (or next) frame renders into, or null before the first sized frame.</summary>
	internal abstract WebGpuViewTarget? Target { get; }

	/// <summary>
	/// Makes sure <see cref="Target"/> is a usable <paramref name="width"/> x <paramref name="height"/> target for the
	/// frame about to open.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="reason">Why there is no usable target, or null.</param>
	/// <returns>True when a usable target of that size exists.</returns>
	internal abstract bool EnsureTarget(int width, int height, out string? reason);

	/// <summary>Called once the frame's encoder is open (before the clear and the renderer).</summary>
	internal virtual void OnFrameOpened()
	{
	}

	/// <summary>
	/// Ends the frame's pass: validates and submits the frame's commands.
	/// </summary>
	/// <exception cref="WebGpuValidationException">The commands failed validation; none of them ran.</exception>
	internal abstract void EndPass();

	/// <summary>Shows the frame <see cref="EndPass"/> submitted.</summary>
	/// <param name="host">The engine's owner, which presents to the surface.</param>
	/// <param name="allowDeferred">True when another frame is sure to follow (the Continuous or PagePaced driver, not
	/// paused): a path that reads frames back may then finish this frame's read-back during the NEXT frame and present the previous
	/// frame now (one frame of latency). False: the frame is presented before this returns. The direct path ignores
	/// it (it presents GPU-resident frames at once).</param>
	internal abstract void Show(IWebGpuRenderEngineHost host, bool allowDeferred);

	/// <summary>
	/// Completes and presents a frame <see cref="Show"/> left pending (allowDeferred), if there is one - when the
	/// driver's ticking stops, so that no frame sits unpresented. Nothing on the paths that never defer.
	/// </summary>
	/// <param name="host">The engine's owner, which presents to the surface.</param>
	internal virtual void FlushPendingFrame(IWebGpuRenderEngineHost host)
	{
	}

	/// <summary>
	/// Errors the device reported since the last call that mean its state can no longer be trusted, joined into one
	/// message; null when there were none.
	/// </summary>
	/// <returns>The message, or null.</returns>
	internal abstract string? TakeErrors();

	/// <summary>Opens whatever error capture device-level work outside a frame needs (DeviceReady).</summary>
	internal virtual void BeginDeviceWork()
	{
	}

	/// <summary>Closes the capture <see cref="BeginDeviceWork"/> opened.</summary>
	/// <returns>The error it caught, or null.</returns>
	internal virtual string? EndDeviceWork() => null;

	/// <summary>
	/// Why this presenter can no longer present (a direct path whose paint side failed), or null while it works.
	/// Read by the engine at the start of every frame.
	/// </summary>
	internal virtual string? FailureReason => null;

	/// <summary>True when <see cref="FailureReason"/> is the head's device going away or being replaced, not a fault of the path.</summary>
	internal virtual bool HeadDeviceGone => false;

	/// <summary>
	/// True when the device the frames run on is gone - lost, or given up by the head - and only a new frame, on another
	/// device, can bring a picture. Any thread.
	/// </summary>
	internal bool DeviceGone => Device.IsLost || HeadDeviceGone;

	/// <summary>Releases the targets, then the device.</summary>
	public abstract void Dispose();
}
