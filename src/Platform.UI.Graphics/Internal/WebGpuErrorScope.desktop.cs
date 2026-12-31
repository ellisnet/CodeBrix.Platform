using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using CodeBrix.GraphicsCore.WebGpu.Native;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// Validation error scopes. The targets open one around everything that can be refused (a texture, a staging buffer, a
/// frame's commands). The direct render path, whose device is the head's - and so are the errors no scope catches -
/// also opens one around every piece of work the view runs on it (a frame, the DeviceReady callbacks) and turns what
/// it caught into a log line and DeviceLost.
/// </summary>
/// <remarks>
/// Allocation-free when nothing was caught: the callback writes into a stack struct and a message string is only
/// made for an actual error.
/// </remarks>
internal static unsafe class WebGpuErrorScope
{
	// How many times Pop pumps the instance before giving up on the callback (each pump is followed by a 1 ms sleep
	// only while it has not come). The callback normally arrives on the first pump.
	private const int PumpAttempts = 2000;

	/// <summary>Opens a validation error scope on <paramref name="device"/>.</summary>
	/// <param name="device">The device.</param>
	internal static void Push(Device device) => Wgpu.DevicePushErrorScope(device, ErrorFilter.Validation);

	/// <summary>Closes the innermost error scope and returns what it caught.</summary>
	/// <param name="instance">The device's instance (pumped until the callback arrives).</param>
	/// <param name="device">The device.</param>
	/// <returns>WebGPU's message for the error the scope caught, or null when it caught none.</returns>
	internal static string? Pop(Instance instance, Device device)
	{
		PopState state = default;
		var info = new PopErrorScopeCallbackInfo
		{
			Mode = CallbackMode.AllowProcessEvents,
			Callback = &OnPopped,
			Userdata1 = &state,
		};

		Wgpu.DevicePopErrorScope(device, info);
		for (var attempt = 0; attempt < PumpAttempts && Volatile.Read(ref state.Called) == 0; attempt++)
		{
			Wgpu.InstanceProcessEvents(instance);
			if (Volatile.Read(ref state.Called) == 0)
			{
				Thread.Sleep(1);
			}
		}

		var message = TakeMessage(state.Message);
		if (state.Called == 0 || state.Status != (uint)PopErrorScopeStatus.Success || state.Type == (uint)ErrorType.NoError)
		{
			return null;
		}

		return string.IsNullOrEmpty(message) ? "WebGPU reported an error with no message." : message;
	}

	private static string? TakeMessage(nint handle)
	{
		if (handle == 0)
		{
			return null;
		}

		var message = GCHandle.FromIntPtr(handle);
		var text = message.Target as string;
		message.Free();
		return text;
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	private static void OnPopped(PopErrorScopeStatus status, ErrorType type, StringView message, void* userdata1, void* userdata2)
	{
		var state = (PopState*)userdata1;
		state->Status = (uint)status;
		state->Type = (uint)type;

		// The message is only valid during the callback; copy it out only when there is an error to report.
		if (status == PopErrorScopeStatus.Success && type != ErrorType.NoError)
		{
			state->Message = GCHandle.ToIntPtr(GCHandle.Alloc(WgpuString.ToManaged(message) ?? string.Empty));
		}

		Volatile.Write(ref state->Called, 1);
	}

	private struct PopState
	{
		public int Called;
		public uint Status;
		public uint Type;
		public nint Message;
	}
}
