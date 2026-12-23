using CodeBrix.Platform.UI.Runtime.Skia.Sdl;

namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// Where a windowed head draws.
/// </summary>
/// <remarks>
/// Member values are pinned: they never renumber when a member is added or removed.
/// </remarks>
public enum HostRenderer
{
	/// <summary>
	/// The GPU, where the head can use one; the head falls back to <see cref="Software"/> by itself and logs one line
	/// saying so. The default.
	/// </summary>
	Gpu = 0,

	/// <summary>
	/// Skia's CPU rasteriser. The head creates no GPU device.
	/// </summary>
	Software = 1,
}

/// <summary>
/// The host-builder call that chooses the renderer.
/// </summary>
public static class HostRendererExtensions
{
	/// <summary>
	/// Chooses the renderer of the windowed heads that draw through SDL windows. Other heads ignore it.
	/// </summary>
	/// <remarks>
	/// Call it once in the host-builder chain; the order relative to the <c>Use...</c> head call does not matter. An
	/// application that does not call it can be switched with the environment variable <c>CODEBRIX_RENDERER</c>
	/// (<c>gpu</c> or <c>software</c>); a call in code always beats the environment.
	/// </remarks>
	/// <param name="builder">The host builder.</param>
	/// <param name="renderer">The renderer.</param>
	/// <returns>The same host builder, for chaining.</returns>
	public static ICodeBrixPlatformHostBuilder UseRenderer(this ICodeBrixPlatformHostBuilder builder, HostRenderer renderer)
	{
		ArgumentNullException.ThrowIfNull(builder);
		if (!Enum.IsDefined(renderer))
		{
			throw new ArgumentOutOfRangeException(nameof(renderer), renderer, "Unknown renderer.");
		}

		RendererSelection.Requested = renderer;
		return builder;
	}
}
