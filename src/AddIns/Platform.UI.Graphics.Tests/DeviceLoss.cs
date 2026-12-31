#nullable enable

using System;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.WebGpu.Native;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.TestHeads;

/// <summary>How a test makes a WebGPU device go away under the view.</summary>
public enum DeviceLossKind
{
	/// <summary>The engine loses the device itself, as after a fault of the driver (reason Unknown).</summary>
	Fault,

	/// <summary>Somebody who has the device's handle destroys it (reason Destroyed).</summary>
	Destroyed,
}

/// <summary>
/// Makes a device go away the two ways the engine reports. Compiled into the add-in's test suite and its UIReqs pair.
/// </summary>
internal static unsafe class DeviceLoss
{
	/// <summary>Loses the device now; the engine's device-lost callback has run when this returns.</summary>
	/// <param name="device">The device.</param>
	/// <param name="kind">How.</param>
	internal static void Cause(Device device, DeviceLossKind kind)
	{
		if (kind == DeviceLossKind.Destroyed)
		{
			Wgpu.DeviceDestroy(device);
			return;
		}

		// The engine's own function for testing a loss (webgpu.h of the desktop engine). It is an export of the native
		// library, not part of the C# binding.
		var library = NativeLibrary.Load(CodeBrixWebGpuNative.LoadedPath);
		try
		{
			var forceLoss = (delegate* unmanaged[Cdecl]<nint, DeviceLostReason, StringView, void>)NativeLibrary.GetExport(library, "wgpuDeviceForceLoss");
			fixed (byte* message = "forced by a test"u8)
			{
				forceLoss(device.Handle, DeviceLostReason.Unknown, WgpuString.FromPinned(message, 16));
			}
		}
		finally
		{
			NativeLibrary.Free(library);
		}
	}
}
