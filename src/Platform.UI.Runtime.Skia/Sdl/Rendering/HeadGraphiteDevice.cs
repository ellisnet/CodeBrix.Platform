using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.UI.Hosting;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// What add-ins get of the GPU device a window is drawn with. It is live: it always answers for the renderer the window
/// has now.
/// </summary>
/// <param name="window">The window.</param>
internal sealed class HeadGraphiteDevice(SdlWindow window) : IHeadGraphiteDevice
{
	/// <inheritdoc />
	public bool IsAvailable => Current is not null;

	/// <inheritdoc />
	public string? UnavailableReason
		=> IsAvailable ? null
			: window.IsClosed ? "the window is closed"
			: !window.Host.Rendering.IsGpuSelected ? "the window is drawn by the software renderer"
			: window.Renderer switch
			{
				GraphiteWindowRenderer => "the GPU device was lost",
				null => "the window was not drawn yet",
				_ => "the window is drawn by the software renderer",
			};

	/// <inheritdoc />
	public SKGraphiteContext? GraphiteContext => Current?.Graphite;

	/// <inheritdoc />
	public SKGraphiteRecorder? Recorder => Current?.Recorder;

	/// <inheritdoc />
	public Instance Instance => Current?.Instance ?? Instance.Null;

	/// <inheritdoc />
	public Adapter Adapter => Current?.Adapter ?? Adapter.Null;

	/// <inheritdoc />
	public Device Device => Current?.Device ?? Device.Null;

	/// <inheritdoc />
	public Queue Queue => Current?.Queue ?? Queue.Null;

	/// <inheritdoc />
	public BackendType Backend => Current?.Backend ?? BackendType.Undefined;

	/// <inheritdoc />
	public bool HasUncapturedErrorHandler => Current is not null;

	/// <inheritdoc />
	public event Action<SKGraphiteContext>? DeviceGoingAway
	{
		add => window.Host.Rendering.DeviceGoingAway += value;
		remove => window.Host.Rendering.DeviceGoingAway -= value;
	}

	private SdlGpuDevice? Current => window.Renderer is GraphiteWindowRenderer { Gpu: { IsUsable: true } gpu } ? gpu : null;

	/// <summary>The object for the window of a root. A window drawn in software has none.</summary>
	/// <remarks>
	/// The renderer is chosen now if the window was not drawn yet, so an add-in that asks early gets the final answer.
	/// Only the main thread can do that; another thread gets an object that becomes available with the first frame.
	/// </remarks>
	/// <param name="root">The root.</param>
	/// <returns>The object, or null.</returns>
	internal static HeadGraphiteDevice? For(XamlRoot root)
	{
		if (XamlRootMap.GetHostForRoot(root) is not SdlWindow { IsClosed: false } window)
		{
			return null;
		}

		var renderer = window.Renderer;
		if (renderer is null && window.Host.Rendering.IsGpuSelected)
		{
			if (!NativeDispatcher.Main.HasThreadAccess)
			{
				return window.GraphiteDevice;
			}

			renderer = window.EnsureRenderer();
		}

		return renderer is GraphiteWindowRenderer ? window.GraphiteDevice : null;
	}
}
