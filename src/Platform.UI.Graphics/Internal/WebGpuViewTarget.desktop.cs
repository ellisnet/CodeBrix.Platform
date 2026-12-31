using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.GraphicsCore.WebGpu.Native.Interop;
using GpuBuffer = CodeBrix.GraphicsCore.WebGpu.Native.Buffer;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// One read-back <see cref="WebGpuViewTarget.BeginReadPixels"/> issued: end or cancel it on the target that made it.
/// The default value is "nothing was issued".
/// </summary>
/// <param name="Target">The target that issued it.</param>
/// <param name="Slot">The staging buffer it copies into.</param>
/// <param name="Sequence">Its number.</param>
internal readonly record struct WebGpuViewReadback(WebGpuViewTarget? Target, int Slot, long Sequence)
{
	/// <summary>False for the default value.</summary>
	internal bool IsValid => Target is not null;
}

/// <summary>
/// An off-screen BGRA texture frames are rendered into, on any <see cref="WebGpuViewDevice"/>: it hands out the
/// frame's encoder, validates the frame's commands in an error scope and submits them, and reads the pixels back - at
/// once (<see cref="ReadPixels"/>) or with the copy overlapping later work (<see cref="BeginReadPixels"/> /
/// <see cref="EndReadPixels"/>).
/// </summary>
/// <remarks>
/// Every member runs on the thread that holds the view's frame, one at a time - except <see cref="ReadPixels"/>, which
/// the direct render path also calls for a capture while no frame writes this target. Dispose it before its device.
/// </remarks>
internal sealed unsafe class WebGpuViewTarget : IWebGpuTextureTarget, IDisposable
{
	private const int BytesPerPixel = 4;

	// WebGPU's required row alignment of a texture-to-buffer copy.
	private const uint CopyRowAlignment = 256;

	// Polls that report the copy finished without the map callback having run before the wait gives up.
	private const int IdlePollAttempts = 1000;

	private const TextureUsage TargetUsage =
		TextureUsage.RenderAttachment | TextureUsage.TextureBinding | TextureUsage.CopySrc | TextureUsage.CopyDst;

	private readonly WebGpuViewDevice _device;
	private readonly ReadbackSlot[] _slots = { new(), new() };
	private readonly uint _rowBytes;
	private long _readbackSequence;
	private int _nextSlot;
	private CommandEncoder _encoder;
	private bool _disposed;

	private WebGpuViewTarget(WebGpuViewDevice device, int width, int height)
	{
		_device = device;
		Width = width;
		Height = height;
		_rowBytes = ((uint)(width * BytesPerPixel) + CopyRowAlignment - 1) & ~(CopyRowAlignment - 1);
	}

	/// <summary>True until the target or its device is disposed.</summary>
	internal bool IsAvailable => !_disposed && _device.IsAvailable;

	/// <summary>Why the last read-back failed or the last pass was rejected, or null.</summary>
	internal string? LastError { get; private set; }

	/// <summary>How many passes were submitted.</summary>
	internal long FrameCount { get; private set; }

	/// <summary>How many read-backs are pending. Tests.</summary>
	internal int PendingReadbackCount => (_slots[0].Sequence != 0 ? 1 : 0) + (_slots[1].Sequence != 0 ? 1 : 0);

	/// <summary>How many times the pixels were read back.</summary>
	internal long ReadbackCount { get; private set; }

	/// <inheritdoc/>
	public Texture Texture { get; private set; }

	/// <inheritdoc/>
	public TextureView TextureView { get; private set; }

	/// <inheritdoc/>
	public TextureFormat Format => WebGpuPresenter.Format;

	/// <inheritdoc/>
	public int Width { get; }

	/// <inheritdoc/>
	public int Height { get; }

	/// <inheritdoc/>
	public int SampleCount => 1;

	/// <inheritdoc/>
	public TextureUsage Usage => TargetUsage;

	/// <inheritdoc/>
	public bool IsInWebGpuPass { get; private set; }

	/// <summary>Creates a target, or says why the device refused it.</summary>
	/// <param name="device">The device.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="reason">Why there is no target, or null.</param>
	/// <returns>The target, or null.</returns>
	internal static WebGpuViewTarget? Create(WebGpuViewDevice device, int width, int height, out string? reason)
	{
		if (!device.IsAvailable)
		{
			reason = "the WebGPU device has been released";
			return null;
		}

		if (width <= 0 || height <= 0)
		{
			reason = $"the size {width}x{height} is not positive";
			return null;
		}

		var target = new WebGpuViewTarget(device, width, height);
		var descriptor = new TextureDescriptor
		{
			Usage = TargetUsage,
			Dimension = TextureDimension.Dimension2D,
			Size = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 },
			Format = WebGpuPresenter.Format,
			MipLevelCount = 1,
			SampleCount = 1,
		};

		// A size the device refuses gives a non-null but INVALID texture: only the scope tells.
		WebGpuErrorScope.Push(device.Device);
		target.Texture = Wgpu.DeviceCreateTexture(device.Device, &descriptor);
		if (!target.Texture.IsNull)
		{
			target.TextureView = Wgpu.TextureCreateView(target.Texture, null);
		}

		var error = WebGpuErrorScope.Pop(device.Instance, device.Device);
		if (error is null && !target.Texture.IsNull)
		{
			reason = null;
			return target;
		}

		reason = $"WebGPU refused the {width}x{height} {WebGpuPresenter.Format} texture: {error ?? "no texture was returned"}";
		target.Dispose();
		return null;
	}

	/// <summary>Opens a pass: the encoder to record into, owned by the target. A null encoder when the target is gone.</summary>
	/// <returns>The encoder.</returns>
	/// <exception cref="InvalidOperationException">A pass is already open.</exception>
	public CommandEncoder BeginWebGpuPass()
	{
		if (IsInWebGpuPass)
		{
			throw new InvalidOperationException("BeginWebGpuPass was called twice without EndWebGpuPass.");
		}

		if (!IsAvailable)
		{
			return CommandEncoder.Null;
		}

		_encoder = Wgpu.DeviceCreateCommandEncoder(_device.Device, null);
		IsInWebGpuPass = !_encoder.IsNull;
		return _encoder;
	}

	/// <summary>Closes the pass: its commands are validated and, when WebGPU accepts them, submitted.</summary>
	/// <exception cref="InvalidOperationException">No pass is open.</exception>
	/// <exception cref="WebGpuValidationException">WebGPU rejected the commands; none of them ran.</exception>
	public void EndWebGpuPass()
	{
		if (!IsInWebGpuPass)
		{
			throw new InvalidOperationException("EndWebGpuPass was called without BeginWebGpuPass.");
		}

		IsInWebGpuPass = false;
		var encoder = _encoder;
		_encoder = CommandEncoder.Null;
		if (Submit(encoder, out _) is { } error)
		{
			LastError = "The WebGPU pass's commands failed validation and were not submitted: " + error;
			throw new WebGpuValidationException(LastError, error);
		}

		FrameCount++;
	}

	// ------------------------------------------------------------------ read-back

	/// <summary>Reads the texture into <paramref name="destination"/> (BGRA, premultiplied) and waits for it.</summary>
	/// <param name="destination">Where to: at least <see cref="Height"/> rows.</param>
	/// <param name="destinationRowBytes">The length of one destination row in bytes.</param>
	/// <returns>False when it failed (<see cref="LastError"/> says why).</returns>
	internal bool ReadPixels(Span<byte> destination, int destinationRowBytes)
	{
		var readback = BeginReadPixels();
		return readback.IsValid && EndReadPixels(readback, destination, destinationRowBytes, TimeSpan.Zero);
	}

	/// <summary>
	/// Submits a copy of the texture into a free staging buffer and asks for its map, without waiting for the GPU: later
	/// work (the next frame included) can be recorded meanwhile. End it with <see cref="EndReadPixels"/> or drop it
	/// with <see cref="CancelReadPixels"/>.
	/// </summary>
	/// <returns>The pending read-back, or the default value when none could be issued (<see cref="LastError"/>).</returns>
	/// <exception cref="InvalidOperationException">A pass is open, or both staging buffers are pending.</exception>
	internal WebGpuViewReadback BeginReadPixels()
	{
		if (IsInWebGpuPass)
		{
			throw new InvalidOperationException("The pixels cannot be read back inside a WebGPU pass.");
		}

		if (!IsAvailable)
		{
			LastError = "The WebGPU device has been released.";
			return default;
		}

		var index = _slots[_nextSlot].Sequence == 0 ? _nextSlot : 1 - _nextSlot;
		var slot = _slots[index];
		if (slot.Sequence != 0)
		{
			throw new InvalidOperationException("Both read-backs are pending: end or cancel the older one first.");
		}

		if (slot.Buffer.IsNull && !CreateStagingBuffer(slot))
		{
			return default;
		}

		var copy = Wgpu.DeviceCreateCommandEncoder(_device.Device, null);
		var source = new TexelCopyTextureInfo { Texture = Texture, Aspect = TextureAspect.All };
		var destination = new TexelCopyBufferInfo
		{
			Buffer = slot.Buffer,
			Layout = new TexelCopyBufferLayout { BytesPerRow = _rowBytes, RowsPerImage = (uint)Height },
		};
		var extent = new Extent3D { Width = (uint)Width, Height = (uint)Height, DepthOrArrayLayers = 1 };
		Wgpu.CommandEncoderCopyTextureToBuffer(copy, &source, &destination, &extent);
		if (Submit(copy, out var submission) is { } error)
		{
			LastError = "The read-back copy failed validation and was not submitted: " + error;
			return default;
		}

		if (slot.State is null)
		{
			slot.State = (MapState*)NativeMemory.Alloc((nuint)sizeof(MapState));
		}

		*slot.State = default;
		var info = new BufferMapCallbackInfo
		{
			Mode = CallbackMode.AllowProcessEvents,
			Callback = &OnMapped,
			Userdata1 = slot.State,
		};
		Wgpu.BufferMapAsync(slot.Buffer, MapMode.Read, 0, StagingSize, info);
		slot.Submission = submission;
		slot.Sequence = ++_readbackSequence;
		_nextSlot = 1 - index;
		return new WebGpuViewReadback(this, index, slot.Sequence);
	}

	/// <summary>Waits for a pending read-back and copies its pixels out.</summary>
	/// <param name="readback">What <see cref="BeginReadPixels"/> returned.</param>
	/// <param name="destination">Where to: at least <see cref="Height"/> rows.</param>
	/// <param name="destinationRowBytes">The length of one destination row in bytes.</param>
	/// <param name="timeout">The longest wait; zero waits without limit.</param>
	/// <returns>False when it failed (<see cref="LastError"/> says why). After a timeout the read-back is still pending;
	/// after every other failure it is gone.</returns>
	/// <exception cref="ArgumentException">The read-back is not pending on this target, or the destination is too small.</exception>
	internal bool EndReadPixels(WebGpuViewReadback readback, Span<byte> destination, int destinationRowBytes, TimeSpan timeout)
	{
		var slot = PendingSlot(readback);
		var tightRow = Width * BytesPerPixel;
		if (destinationRowBytes < tightRow || destination.Length < ((long)destinationRowBytes * (Height - 1)) + tightRow)
		{
			throw new ArgumentException($"The destination is too small for {Width}x{Height} pixels.", nameof(destination));
		}

		if (!WaitForMap(slot, timeout))
		{
			return false;
		}

		var pixels = (byte*)Wgpu.BufferGetConstMappedRange(slot.Buffer, 0, StagingSize);
		if (pixels is null)
		{
			LastError = "The mapped read-back buffer has no pixels.";
			CancelSlot(slot);
			return false;
		}

		fixed (byte* first = destination)
		{
			FastMemory.CopyRows(pixels, _rowBytes, first, (nuint)destinationRowBytes, (nuint)tightRow, (nuint)Height);
		}

		Wgpu.BufferUnmap(slot.Buffer);
		slot.Sequence = 0;
		ReadbackCount++;
		return true;
	}

	/// <summary>Drops a pending read-back; its staging buffer is free again. Does nothing when it is not pending any more.</summary>
	/// <param name="readback">What <see cref="BeginReadPixels"/> returned.</param>
	internal void CancelReadPixels(WebGpuViewReadback readback)
	{
		if (!_disposed && ReferenceEquals(readback.Target, this) && _slots[readback.Slot].Sequence == readback.Sequence)
		{
			CancelSlot(_slots[readback.Slot]);
		}
	}

	/// <summary>Releases the texture, the staging buffers and whatever is still pending on them.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		if (!_encoder.IsNull)
		{
			Wgpu.CommandEncoderRelease(_encoder);
			_encoder = CommandEncoder.Null;
			IsInWebGpuPass = false;
		}

		foreach (var slot in _slots)
		{
			ReleaseSlot(slot);
		}

		if (!TextureView.IsNull)
		{
			Wgpu.TextureViewRelease(TextureView);
			TextureView = TextureView.Null;
		}

		if (!Texture.IsNull)
		{
			Wgpu.TextureRelease(Texture);
			Texture = Texture.Null;
		}

		_disposed = true;
	}

	private nuint StagingSize => (nuint)_rowBytes * (nuint)Height;

	// Finishes and submits the encoder inside one validation error scope, so an error in a recorded command (reported
	// at finish) and one only submission can find (a destroyed resource) are both caught. WebGPU runs nothing of a
	// command buffer it rejects. Returns null, or WebGPU's message.
	private string? Submit(CommandEncoder encoder, out ulong submission)
	{
		WebGpuErrorScope.Push(_device.Device);
		var commands = Wgpu.CommandEncoderFinish(encoder, null);
		submission = commands.IsNull ? 0 : Wgpu.QueueSubmitForIndex(_device.Queue, 1, &commands);
		var error = WebGpuErrorScope.Pop(_device.Instance, _device.Device);
		if (!commands.IsNull)
		{
			Wgpu.CommandBufferRelease(commands);
		}

		Wgpu.CommandEncoderRelease(encoder);
		return error;
	}

	private bool CreateStagingBuffer(ReadbackSlot slot)
	{
		var descriptor = new BufferDescriptor { Usage = BufferUsage.CopyDst | BufferUsage.MapRead, Size = StagingSize };
		WebGpuErrorScope.Push(_device.Device);
		var buffer = Wgpu.DeviceCreateBuffer(_device.Device, &descriptor);
		var error = WebGpuErrorScope.Pop(_device.Instance, _device.Device);
		if (error is null && !buffer.IsNull)
		{
			slot.Buffer = buffer;
			return true;
		}

		if (!buffer.IsNull)
		{
			Wgpu.BufferRelease(buffer);
		}

		LastError = $"WebGPU refused the {StagingSize}-byte read-back buffer: {error ?? "no buffer was returned"}";
		return false;
	}

	private ReadbackSlot PendingSlot(WebGpuViewReadback readback)
	{
		if (_disposed || !ReferenceEquals(readback.Target, this) || _slots[readback.Slot].Sequence != readback.Sequence)
		{
			throw new ArgumentException("The read-back is not pending on this target.", nameof(readback));
		}

		return _slots[readback.Slot];
	}

	private bool WaitForMap(ReadbackSlot slot, TimeSpan timeout)
	{
		var started = Stopwatch.GetTimestamp();
		var idlePolls = 0;
		while (!IsReported(slot))
		{
			var wait = TimeSpan.Zero;
			if (timeout > TimeSpan.Zero)
			{
				wait = timeout - Stopwatch.GetElapsedTime(started);
				if (wait <= TimeSpan.Zero)
				{
					LastError = $"The read-back did not complete within {timeout.TotalMilliseconds} ms.";
					return false;
				}
			}

			var result = Wgpu.PollDevice(_device.Device, true, wait, slot.Submission);
			if (IsReported(slot))
			{
				break;
			}

			if (result is CodebrixPollResult.DeviceLost or CodebrixPollResult.Error or CodebrixPollResult.InvalidSubmissionIndex)
			{
				LastError = $"The read-back cannot complete: the device poll reported {result}.";
				CancelSlot(slot);
				return false;
			}

			// The copy is done; its map callback normally ran inside that poll. Give it a few more.
			if (result != CodebrixPollResult.Timeout && ++idlePolls >= IdlePollAttempts)
			{
				LastError = "The GPU finished the read-back copy but its staging buffer was never mapped.";
				CancelSlot(slot);
				return false;
			}

			Thread.Yield();
		}

		if (slot.State->Status == (uint)MapAsyncStatus.Success)
		{
			return true;
		}

		LastError = $"The read-back buffer could not be mapped ({(MapAsyncStatus)slot.State->Status}).";
		slot.Sequence = 0;
		return false;
	}

	private static bool IsReported(ReadbackSlot slot) => Volatile.Read(ref slot.State->Phase) == MapState.Reported;

	// Drops the slot's read-back. A completed map is unmapped; a failed one was never mapped. A map still waiting is
	// aborted by the unmap, but its callback only runs at some later poll: the state block is then left to it.
	private static void CancelSlot(ReadbackSlot slot)
	{
		slot.Sequence = 0;
		var waiting = Interlocked.CompareExchange(ref slot.State->Phase, MapState.Abandoned, MapState.Waiting) == MapState.Waiting;
		if (waiting)
		{
			slot.State = null;
			Wgpu.BufferUnmap(slot.Buffer);
		}
		else if (slot.State->Status == (uint)MapAsyncStatus.Success)
		{
			Wgpu.BufferUnmap(slot.Buffer);
		}
	}

	private static void ReleaseSlot(ReadbackSlot slot)
	{
		if (slot.Sequence != 0)
		{
			CancelSlot(slot);
		}

		if (!slot.Buffer.IsNull)
		{
			Wgpu.BufferRelease(slot.Buffer);
			slot.Buffer = GpuBuffer.Null;
		}

		if (slot.State is not null)
		{
			NativeMemory.Free(slot.State);
			slot.State = null;
		}
	}

	// Runs inside a poll or an event pump, on whatever thread does that.
	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static void OnMapped(MapAsyncStatus status, StringView message, void* userdata1, void* userdata2)
	{
		var state = (MapState*)userdata1;
		state->Status = (uint)status;
		if (Interlocked.CompareExchange(ref state->Phase, MapState.Reported, MapState.Waiting) == MapState.Abandoned)
		{
			NativeMemory.Free(state);
		}
	}

	// What a map callback writes. It is the slot's while Waiting or Reported, and the callback's to free once Abandoned.
	private struct MapState
	{
		public const int Waiting = 0;
		public const int Reported = 1;
		public const int Abandoned = 2;

		public int Phase;
		public uint Status;
	}

	private sealed class ReadbackSlot
	{
		public GpuBuffer Buffer;
		public MapState* State;
		public ulong Submission;

		// 0: free. Otherwise the number of the read-back pending in it.
		public long Sequence;
	}
}
