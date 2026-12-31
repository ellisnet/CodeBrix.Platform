using System;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Graphics.Internal;
using Xunit;

namespace CodeBrix.Platform.PlayTest.Graphics.Tests;

/// <summary>
/// Whether this machine has a WebGPU adapter, asked once per process. Every GPU test calls <see cref="RequireAdapter"/>
/// first, so a machine without one reports the tests as skipped WITH the engine's own reason instead of failing.
/// </summary>
internal static class TestGpu
{
	private static readonly Lazy<string?> MissingReason = new(Probe);

	/// <summary>Skips the calling test when no WebGPU device can be created here.</summary>
	internal static void RequireAdapter()
	{
		var reason = MissingReason.Value;
		Assert.SkipWhen(reason is not null, "No WebGPU adapter on this machine: " + reason);
	}

	/// <summary>A device factory that always fails: a backend this platform's native library does not have.</summary>
	/// <param name="options">Ignored.</param>
	/// <param name="reason">The engine's reason.</param>
	/// <returns>Null.</returns>
	internal static WebGpuViewDevice? CreateAbsentDevice(WebGpuDeviceOptions? options, out string? reason) =>
		WebGpuViewDevice.CreateOwned(new WebGpuDeviceOptions
		{
			Backends = OperatingSystem.IsMacOS() ? InstanceBackend.DX12 : InstanceBackend.Metal,
		}, out reason);

	private static string? Probe()
	{
		using var device = WebGpuViewDevice.CreateOwned(null, out var reason);
		return device is null ? reason ?? "no reason given" : null;
	}
}
