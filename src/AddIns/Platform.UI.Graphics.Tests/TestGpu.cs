using System;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.Graphics.Internal;
using Xunit;
using DeviceRenderPath = CodeBrix.GraphicsCore.WebGpu.Native.WebGpuRenderPath;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The WebGPU device of this suite: the platform's software adapter (Mesa's lavapipe, WARP), so the tests need no
/// graphics card and touch none. Every GPU test calls <see cref="RequireAdapter"/> first, so a machine without that
/// adapter reports the tests as skipped WITH the engine's own reason instead of failing.
/// </summary>
internal static class TestGpu
{
	private static readonly Lazy<string?> MissingReason = new(Probe);

	/// <summary>Skips the calling test when no WebGPU device can be created here.</summary>
	internal static void RequireAdapter()
	{
		var reason = MissingReason.Value;
		Assert.SkipWhen(reason is not null, "No software WebGPU adapter on this machine: " + reason);
	}

	/// <summary>New options that ask for the software adapter.</summary>
	/// <returns>The options.</returns>
	internal static WebGpuDeviceOptions Options() => new() { RenderPath = DeviceRenderPath.Cpu };

	/// <summary>The engines' device factory: what the options say, or the software adapter without options.</summary>
	/// <param name="options">The options, or null.</param>
	/// <param name="reason">Why there is no device, or null.</param>
	/// <returns>The device, or null.</returns>
	internal static WebGpuViewDevice? CreateDevice(WebGpuDeviceOptions? options, out string? reason) =>
		WebGpuViewDevice.CreateOwned(options ?? Options(), out reason);

	/// <summary>Options no adapter of this platform can satisfy (a backend its native library does not have).</summary>
	/// <returns>The options.</returns>
	internal static WebGpuDeviceOptions AbsentOptions() => new()
	{
		RenderPath = DeviceRenderPath.GpuAuto,
		Backends = OperatingSystem.IsMacOS() ? InstanceBackend.DX12 : InstanceBackend.Metal,
	};

	/// <summary>A device factory that always fails.</summary>
	/// <param name="options">Ignored.</param>
	/// <param name="reason">The engine's reason.</param>
	/// <returns>Null.</returns>
	internal static WebGpuViewDevice? CreateAbsentDevice(WebGpuDeviceOptions? options, out string? reason) =>
		WebGpuViewDevice.CreateOwned(AbsentOptions(), out reason);

	/// <summary>A head that draws on a GPU, or a skipped test.</summary>
	/// <returns>The head (the caller disposes it).</returns>
	internal static TestGraphiteHead CreateHeadOrSkip()
	{
		RequireAdapter();
		var head = TestGraphiteHead.TryCreate(out var reason);
		Assert.SkipWhen(head is null, "No Graphite context on this machine's software adapter: " + reason);
		return head!;
	}

	private static string? Probe()
	{
		using var device = WebGpuViewDevice.CreateOwned(Options(), out var reason);
		return device is null ? reason ?? "no reason given" : null;
	}
}
