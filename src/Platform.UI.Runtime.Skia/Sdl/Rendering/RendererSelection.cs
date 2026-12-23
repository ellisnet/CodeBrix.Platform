using CodeBrix.Platform.UI.Hosting;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Which renderer the host tries first, and what decided it. Apart from <see cref="Requested"/> it is a pure rule, so it
/// can be tested without a window.
/// </summary>
internal static class RendererSelection
{
	/// <summary>The environment variable read when the application chose nothing.</summary>
	internal const string RendererVariable = "CODEBRIX_RENDERER";

	/// <summary>The older variable that forces software rendering in a Wayland session.</summary>
	internal const string WaylandNoGpuVariable = "CODEBRIX_WAYLAND_NO_GPU";

	/// <summary>What the application chose with <c>UseRenderer</c>, or null.</summary>
	internal static HostRenderer? Requested { get; set; }

	/// <summary>
	/// Chooses the renderer: the application's own call first, then the environment, then the GPU.
	/// </summary>
	/// <param name="requested">What the application chose, or null.</param>
	/// <param name="rendererVariable">The value of <see cref="RendererVariable"/>, or null.</param>
	/// <param name="waylandNoGpuVariable">The value of <see cref="WaylandNoGpuVariable"/>, or null.</param>
	/// <param name="isWayland">Whether SDL runs on its Wayland driver; the older variable means nothing elsewhere.</param>
	/// <returns>The renderer to try first, and what decided it.</returns>
	internal static (HostRenderer Renderer, string Reason) Choose(HostRenderer? requested, string? rendererVariable, string? waylandNoGpuVariable, bool isWayland)
	{
		if (requested is { } chosen)
		{
			return (chosen, "UseRenderer");
		}

		var value = rendererVariable?.Trim();
		if (string.Equals(value, "software", StringComparison.OrdinalIgnoreCase))
		{
			return (HostRenderer.Software, RendererVariable);
		}

		if (string.Equals(value, "gpu", StringComparison.OrdinalIgnoreCase))
		{
			return (HostRenderer.Gpu, RendererVariable);
		}

		return isWayland && waylandNoGpuVariable == "1"
			? (HostRenderer.Software, WaylandNoGpuVariable)
			: (HostRenderer.Gpu, "default");
	}
}
