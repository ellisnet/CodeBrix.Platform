#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;

namespace CodeBrix.Platform.Graphics;

/// <summary>
/// The one GPU device a head draws its windows with: its WebGPU instance, device and queue, and the Graphite context
/// and recorder the compositor draws on. An add-in that produces GPU content (video frames, WebGPU views) creates its
/// textures and images on it, so the window draws them without a copy through the processor.
/// </summary>
/// <remarks>
/// <para>
/// Resolved per window, through <c>CodeBrix.Platform.Foundation.Extensibility.ApiExtensibility.CreateInstance</c> with
/// the element's <c>XamlRoot</c> as owner, exactly like the heads' other per-window extensions. A head registers one
/// builder at start-up (a second registration throws) and the builder answers <see langword="null"/> for a window that
/// has no such device. A head that renders on the CPU registers nothing. Without a device, or while
/// <see cref="IsAvailable"/> is false, the add-in uses its CPU path.
/// </para>
/// <para>
/// A resolved object is live: it reads the window's renderer on every call. The head owns everything it hands out: a
/// consumer never disposes, destroys or releases any of it, and disposes its own objects (images, textures) before it
/// lets go of the window. When the device is lost and the head creates a new one, <see cref="Recorder"/> returns a
/// different object; a consumer that keeps GPU images compares it with the one it made them with and, when it changed,
/// drops them and makes new ones.
/// </para>
/// <para>
/// The WebGPU device may be used from any thread. <see cref="GraphiteContext"/> and <see cref="Recorder"/> may not:
/// use them on the head's render thread, inside a paint callback. The head snaps, inserts and submits the recorder's
/// work once per frame, so a consumer only draws on it; WebGPU work the frame shows must be submitted to
/// <see cref="IWebGpuDeviceSource.Queue"/> before the paint callback returns.
/// </para>
/// </remarks>
internal interface IHeadGraphiteDevice : IWebGpuDeviceSource
{
	/// <summary>
	/// True while the head's device exists and can be used. While it is false the handles inherited from
	/// <see cref="IWebGpuDeviceSource"/> are null handles, and <see cref="GraphiteContext"/> and <see cref="Recorder"/>
	/// are <see langword="null"/>.
	/// </summary>
	bool IsAvailable { get; }

	/// <summary>
	/// Why <see cref="IsAvailable"/> is false (no adapter, software rendering was asked for, the device was lost, the
	/// window is closed, the first frame has not been drawn yet), or <see langword="null"/> when it is true.
	/// </summary>
	string? UnavailableReason { get; }

	/// <summary>The Graphite context the head submits its frames with.</summary>
	SKGraphiteContext? GraphiteContext { get; }

	/// <summary>
	/// The recorder of the canvas the compositor draws the window on. It is created with an image provider, so raster
	/// images draw on it too.
	/// </summary>
	SKGraphiteRecorder? Recorder { get; }

	/// <summary>
	/// Raised before the head gives up or destroys a GPU device, with the Graphite context of that device: after a loss,
	/// when the head changes to the software renderer, and when the application ends. A window that closes is not one of
	/// these; the device is the process's.
	/// </summary>
	/// <remarks>
	/// <para>
	/// For a consumer that uses the device from a thread of its own. Destroying a device frees the memory such a thread may
	/// be writing into, so the consumer stops that work, and has it stopped when it returns. One that uses the device in
	/// paint callbacks only needs none of this.
	/// </para>
	/// <para>
	/// Raised on the head's main thread, between two frames. The device and the context still exist during the call, except
	/// that work on a lost device has no effect. A handler lets go of what it made with that context and returns; it does
	/// not draw, and waits for nothing but its own threads. After a loss the windows may be on a new device already: compare
	/// the context with the one in use. The device the window has afterwards is asked for as ever, at the next paint.
	/// </para>
	/// </remarks>
	event Action<SKGraphiteContext>? DeviceGoingAway;
}
