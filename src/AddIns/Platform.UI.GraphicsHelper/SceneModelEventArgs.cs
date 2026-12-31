using System;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// What <see cref="ModelSceneRenderer.ModelLoaded"/>, <see cref="ModelSceneRenderer.ModelFailed"/> and
/// <see cref="ModelView.ModelFailed"/> tell: which model, and why it could not be loaded.
/// </summary>
public sealed class SceneModelEventArgs : EventArgs
{
	internal SceneModelEventArgs(SceneModel model, Exception error)
	{
		Model = model;
		Error = error;
	}

	/// <summary>
	/// The model. <see langword="null"/> in one case: a <see cref="ModelSceneRenderer.ModelFailed"/> raised because the picture
	/// of <see cref="ModelSceneRenderer.Skybox"/> could not be loaded.
	/// </summary>
	public SceneModel Model { get; }

	/// <summary>Why it could not be loaded; <see langword="null"/> for <see cref="ModelSceneRenderer.ModelLoaded"/>.</summary>
	public Exception Error { get; }
}
