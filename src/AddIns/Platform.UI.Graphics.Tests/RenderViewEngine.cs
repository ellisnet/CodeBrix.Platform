using CodeBrix.Platform.UI.Graphics.Internal;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>The desktop's engine behind a view, for the tests that look at more than the provider contract shows.</summary>
internal static class RenderViewEngine
{
	/// <summary>The provider of <paramref name="view"/>, which on the desktop is a <see cref="WebGpuRenderEngine"/>.</summary>
	/// <param name="view">The view.</param>
	/// <returns>The engine.</returns>
	internal static WebGpuRenderEngine Engine(this WebGpuRenderView view) => (WebGpuRenderEngine)view.Provider;
}
