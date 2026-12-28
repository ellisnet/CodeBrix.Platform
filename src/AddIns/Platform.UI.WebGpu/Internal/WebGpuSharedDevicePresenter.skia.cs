using System;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Extensions.Logging;
using CodeBrix.Platform.Graphics;
using Microsoft.Extensions.Logging;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.WebGpu.Internal;

/// <summary>
/// What the paint side of the direct render path reads: the most recently published frame as an image on the head's
/// own Graphite recorder. Implemented by <see cref="WebGpuSharedDevicePresenter"/>; the surface holds one while the
/// path runs.
/// </summary>
internal interface IWebGpuDirectFrameSource
{
	/// <summary>
	/// The latest published frame as a GfxImage the head's canvas samples, or null when there is none (or the path
	/// has failed). The image is BORROWED and cached by the source - draw it, never dispose it. Called from the paint
	/// (with the surface's gate held).
	/// </summary>
	/// <returns>The image, or null.</returns>
	GfxImage? AcquirePaintImage();

	/// <summary>An independent raster copy of the latest published frame (the caller owns it), or null. Any thread.</summary>
	/// <returns>The copy, or null.</returns>
	GfxImage? CaptureFrame();
}

/// <summary>
/// Which step of the direct render path a test (or a diagnostic run) makes fail on purpose, to prove the fallback to
/// Readback at that step.
/// </summary>
internal enum WebGpuDirectFailurePoint
{
	/// <summary>Nothing is forced to fail.</summary>
	None = 0,

	/// <summary>Taking the head's device is reported as refused.</summary>
	Device = 1,

	/// <summary>Creating the frame textures on the head's device is reported as refused.</summary>
	Target = 2,

	/// <summary>Wrapping a published frame as an image on the head's recorder returns nothing (the paint side).</summary>
	Wrap = 3,
}

/// <summary>
/// The DIRECT render path: the view's frames run on the head's OWN WebGPU device (<see cref="IHeadGraphiteDevice"/>),
/// into textures the size of the element, and the paint draws the newest finished texture through the head's Graphite
/// recorder - no processor readback and no copy.
/// </summary>
/// <remarks>
/// <para>
/// <b>Frame textures.</b> THREE textures. A frame renders into one that is neither the newest published one nor the one
/// the paint last drew: the head RECORDS each window frame into a picture and draws that picture later, possibly more
/// than once, so the texture the newest picture shows, the newest published one and the one being written must all
/// differ.
/// </para>
/// <para>
/// <b>Order.</b> A frame is submitted to the head's queue before it is published, and the head submits its own
/// recording after the paint that drew it. Work on one queue runs in submission order, so the window always samples a
/// finished frame; nothing waits.
/// </para>
/// <para>
/// <b>Paint side.</b> Each texture is wrapped ONCE as an image on the head's recorder, inside the paint callback (the
/// recorder belongs to the head's render thread), and the wrapper is cached. A wrapper holds its own reference on the
/// texture, which Skia's release callback drops when Skia and the GPU work that sampled it are done, so a texture a
/// recorded picture still shows outlives a resize or the view's teardown for exactly as long as needed.
/// </para>
/// <para>
/// <b>Errors.</b> The device is the head's, and so are the errors no scope catches. Every frame and the DeviceReady
/// callbacks therefore run inside a validation error scope this class opens and closes; what a scope catches is
/// reported through <see cref="TakeErrors"/> / <see cref="EndDeviceWork"/> (log line + DeviceLost).
/// </para>
/// </remarks>
internal sealed class WebGpuSharedDevicePresenter : WebGpuPresenter, IWebGpuDirectFrameSource
{
	/// <summary>How many frame textures the path keeps (see the remarks).</summary>
	internal const int SlotCount = 3;

	private readonly IHeadGraphiteDevice _head;
	private readonly WebGpuViewDevice _device;
	private readonly Slot[] _slots = new Slot[SlotCount];
	private readonly object _slotsGate = new();

	private int _write = -1;          // frame thread only
	private volatile int _published = -1;
	private volatile int _painted = -1;
	private string? _frameScopeError;
	private bool _frameScopeOpen;
	private volatile string? _failure;
	private bool _disposed;

	private WebGpuSharedDevicePresenter(IHeadGraphiteDevice head, WebGpuRenderPath path)
	{
		_head = head;
		_device = WebGpuViewDevice.Share(head);
		Path = path;
		for (var i = 0; i < SlotCount; i++)
		{
			_slots[i] = new Slot();
		}
	}

	/// <summary>Forces one step of the direct path to fail (tests and diagnostic runs; None in production).</summary>
	internal static WebGpuDirectFailurePoint InjectedFailure { get; set; }

	/// <summary>
	/// Returns the presenter on the head's device, or null with the reason when it cannot be used.
	/// </summary>
	/// <param name="head">The head's device, available now.</param>
	/// <param name="path">The render path this device means.</param>
	/// <param name="reason">Why there is no presenter, or null.</param>
	/// <returns>The presenter, or null.</returns>
	internal static WebGpuSharedDevicePresenter? TryCreate(IHeadGraphiteDevice head, WebGpuRenderPath path, out string? reason)
	{
		if (InjectedFailure == WebGpuDirectFailurePoint.Device)
		{
			reason = "the head's device was refused (injected failure)";
			return null;
		}

		if (head.Device.IsNull || head.Queue.IsNull)
		{
			reason = "the head hands out no WebGPU device";
			return null;
		}

		reason = null;
		return new WebGpuSharedDevicePresenter(head, path);
	}

	/// <summary>The render path of the head's backend.</summary>
	/// <param name="backend">The backend the head's device runs on.</param>
	/// <returns>The direct path's name.</returns>
	internal static WebGpuRenderPath PathFor(BackendType backend) => backend switch
	{
		BackendType.Metal => WebGpuRenderPath.DirectMetal,
		BackendType.D3D12 => WebGpuRenderPath.DirectD3D12,
		_ => WebGpuRenderPath.DirectVulkan,
	};

	/// <summary>The head's device seam.</summary>
	internal IHeadGraphiteDevice Head => _head;

	/// <inheritdoc/>
	internal override WebGpuRenderPath Path { get; }

	/// <inheritdoc/>
	internal override WebGpuViewDevice Device => _device;

	/// <inheritdoc/>
	internal override WebGpuViewTarget? Target => _write >= 0 ? _slots[_write].Target : null;

	/// <inheritdoc/>
	internal override string? FailureReason => _failure ?? (HeadDeviceGone ? _head.UnavailableReason ?? "the head's GPU device was replaced" : null);

	/// <inheritdoc/>
	internal override bool HeadDeviceGone => _failure is null && !(_head.IsAvailable && _device.IsSameDevice(_head));

	/// <summary>The index of the newest published texture (-1: none yet). Tests.</summary>
	internal int PublishedSlot => _published;

	/// <summary>The index of the texture the paint drew last (-1: none yet). Tests.</summary>
	internal int PaintedSlot => _painted;

	/// <summary>The index of the texture the open frame renders into (-1 outside a frame). Tests.</summary>
	internal int WriteSlot => _write;

	/// <summary>
	/// How many processor readbacks the frame textures in use have performed: zero unless something was captured (the
	/// paint samples them on the GPU). Tests.
	/// </summary>
	internal long ReadbackCount => Count(static target => target.ReadbackCount);

	/// <summary>How many frames the frame textures in use have submitted. Tests.</summary>
	internal long FrameCount => Count(static target => target.FrameCount);

	private long Count(Func<WebGpuViewTarget, long> counter)
	{
		long count = 0;
		lock (_slotsGate)
		{
			foreach (var slot in _slots)
			{
				count += slot.Target is { } target ? counter(target) : 0;
			}
		}

		return count;
	}

	// ------------------------------------------------------------------ frame side (frame gate held)

	/// <summary>
	/// Picks the texture this frame renders into - never the newest published one nor the one the paint drew last -
	/// and makes sure it is <paramref name="width"/> x <paramref name="height"/> (a new size is a new texture; the old
	/// one's wrapper is let go, and Skia's release keeps the texture alive while a picture still shows it).
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="reason">Why there is no usable target, or null.</param>
	/// <returns>True when a usable target exists.</returns>
	internal override bool EnsureTarget(int width, int height, out string? reason)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		reason = null;
		var published = _published;
		var painted = _painted;
		var index = 0;
		while (index == published || index == painted)
		{
			index++;
		}

		if (InjectedFailure == WebGpuDirectFailurePoint.Target)
		{
			reason = "the frame texture was refused (injected failure)";
			_failure = reason;
			return false;
		}

		var slot = _slots[index];
		if (slot.Target is { } current && current.Width == width && current.Height == height)
		{
			_write = index;
			return true;
		}

		RetireSlot(slot);

		var target = WebGpuViewTarget.Create(_device, width, height, out reason);
		if (target is null)
		{
			_failure = "the frame texture could not be created on the head's device: " + reason;
			return false;
		}

		lock (_slotsGate)
		{
			slot.Target = target;
		}

		_write = index;
		return true;
	}

	/// <summary>Opens the frame's validation error scope (the errors no scope catches go to the head, not to us).</summary>
	internal override void OnFrameOpened()
	{
		_frameScopeError = null;
		WebGpuErrorScope.Push(_device.Device);
		_frameScopeOpen = true;
	}

	/// <summary>Closes the frame's error scope, then validates and submits the frame's commands on the head's queue.</summary>
	/// <exception cref="WebGpuValidationException">The frame's commands failed validation; none of them ran.</exception>
	internal override void EndPass()
	{
		if (_frameScopeOpen)
		{
			_frameScopeOpen = false;
			_frameScopeError = WebGpuErrorScope.Pop(_device.Instance, _device.Device);
		}

		_slots[_write].Target!.EndWebGpuPass();
	}

	/// <summary>Publishes the frame <see cref="EndPass"/> submitted and asks the surface to show it.</summary>
	/// <param name="host">The engine's owner.</param>
	/// <param name="allowDeferred">Ignored: a GPU-resident frame is published at once, on every driver.</param>
	internal override void Show(IWebGpuRenderEngineHost host, bool allowDeferred)
	{
		var index = _write;
		_write = -1;
		if (index < 0)
		{
			return;
		}

		lock (_slotsGate)
		{
			_published = index;
		}

		host.PresentDirect(this);
	}

	/// <summary>What the frame's error scope caught (device-level calls the renderer made during the frame), or null.</summary>
	/// <returns>The message, or null.</returns>
	internal override string? TakeErrors()
	{
		var error = _frameScopeError;
		_frameScopeError = null;
		_write = -1;
		return error;
	}

	/// <inheritdoc/>
	internal override void BeginDeviceWork() => WebGpuErrorScope.Push(_device.Device);

	/// <inheritdoc/>
	internal override string? EndDeviceWork() => WebGpuErrorScope.Pop(_device.Instance, _device.Device);

	// ------------------------------------------------------------------ paint side (surface gate held)

	/// <inheritdoc/>
	public GfxImage? AcquirePaintImage()
	{
		lock (_slotsGate)
		{
			var index = _published;
			if (index < 0 || _disposed || FailureReason is not null)
			{
				return null;
			}

			var image = EnsureWrapped(_slots[index]);
			if (image is not null)
			{
				_painted = index;
			}

			return image;
		}
	}

	/// <summary>
	/// Reads the published texture back with a WebGPU copy. That needs neither the head's recorder nor its render
	/// thread, and the slot gate keeps every frame off that texture meanwhile.
	/// </summary>
	/// <returns>The copy, or null.</returns>
	public unsafe GfxImage? CaptureFrame()
	{
		lock (_slotsGate)
		{
			var index = _published;
			if (index < 0 || _disposed || FailureReason is not null || _slots[index].Target is not { } target)
			{
				return null;
			}

			var copy = new GfxBitmap(new GfxImageInfo(target.Width, target.Height, GfxColorType.Bgra8888, GfxAlphaType.Premul));
			if (!target.ReadPixels(new Span<byte>((void*)copy.GetPixels(), copy.ByteCount), copy.RowBytes))
			{
				copy.Dispose();
				return null;
			}

			copy.SetImmutable();
			return GfxImage.FromBitmap(copy);
		}
	}

	// _slotsGate held, inside the head's paint. The slot's cached wrapper, made once per texture.
	private GfxImage? EnsureWrapped(Slot slot)
	{
		string reason;

		// An injected failure applies to every paint, cached wrapper or not, so a running path can be made to fail.
		if (InjectedFailure == WebGpuDirectFailurePoint.Wrap)
		{
			reason = "the frame texture could not be wrapped as an image on the head's recorder (injected failure)";
		}
		else
		{
			if (slot.Image is { } cached)
			{
				return cached;
			}

			if (slot.Target is not { } target)
			{
				return null;
			}

			if (_head.Recorder is not { } recorder)
			{
				reason = "the head has no Graphite recorder";
			}
			else if ((slot.Image = Wrap(target, recorder)) is { } image)
			{
				return image;
			}
			else
			{
				reason = "GfxImage.FromTexture returned null for the frame texture on the head's recorder";
			}
		}

		_failure = reason;
		if (this.Log().IsEnabled(LogLevel.Debug))
		{
			this.Log().Debug("Direct frame wrap failed: " + reason);
		}

		return null;
	}

	// The wrapper's own reference on the texture is dropped by Skia's release callback - also when Skia refuses the
	// texture, so the reference makes sure the release happens exactly once either way.
	private static GfxImage? Wrap(WebGpuViewTarget target, GfxGpuRecorder recorder)
	{
		using var backend = GfxGpuBackendTexture.CreateWebGpu(target.Texture.Handle);
		if (backend is null)
		{
			return null;
		}

		var reference = new WrappedTextureReference(target.Texture);
		var image = GfxImage.FromTexture(recorder, backend, GfxColorType.Bgra8888, GfxAlphaType.Premul, null, reference.Release);
		if (image is null)
		{
			reference.Release();
		}

		return image;
	}

	// Drops a slot's wrapper and target. The wrapper is OUR reference only (a recorded picture may hold more); the
	// texture lives on until Skia's release callback.
	private void RetireSlot(Slot slot)
	{
		GfxImage? image;
		WebGpuViewTarget? target;
		lock (_slotsGate)
		{
			image = slot.Image;
			target = slot.Target;
			slot.Image = null;
			slot.Target = null;
		}

		image?.Dispose();
		target?.Dispose();
	}

	/// <summary>
	/// Releases the textures' wrappers and targets, then this object's references on the head's device. Also right when
	/// the head has already let go of its device: every object released here holds what it needs.
	/// </summary>
	public override void Dispose()
	{
		lock (_slotsGate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}

		foreach (var slot in _slots)
		{
			RetireSlot(slot);
		}

		_device.Dispose();
	}

	private sealed class Slot
	{
		public WebGpuViewTarget? Target;
		public GfxImage? Image;
	}

	// The wrapper's own reference on a frame texture, released exactly once.
	private sealed class WrappedTextureReference
	{
		private readonly Texture _texture;
		private int _released;

		public WrappedTextureReference(Texture texture)
		{
			_texture = texture;
			Wgpu.TextureAddRef(texture);
		}

		public void Release()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				Wgpu.TextureRelease(_texture);
			}
		}
	}
}
