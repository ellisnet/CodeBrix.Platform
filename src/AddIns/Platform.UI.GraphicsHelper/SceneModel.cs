using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Graphics3D;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// One model of a <see cref="ModelSceneRenderer"/>: where it comes from, where it stands and which clip it plays. The object
/// stays the same while the scene loses its device and loads its models again.
/// </summary>
/// <remarks>
/// <see cref="ModelSceneRenderer.AddModel(Uri, ModelLoadOptions)"/> creates it. The members may be used from any thread, except
/// that <see cref="Model"/> belongs to the thread that runs the frames.
/// </remarks>
public sealed class SceneModel
{
	private readonly object _gate = new();
	private Matrix4x4 _transform = Matrix4x4.Identity;
	private string _animationClip;
	private IReadOnlyList<string> _animationNames = Array.Empty<string>();
	private Model _model;

	// The frame thread's own state.
	private ModelInstance _instance;
	private int _playingClip = -1;

	internal SceneModel(string name, Uri source, Func<CancellationToken, Task<Stream>> openGlb, ModelLoadOptions options)
	{
		Name = name;
		Source = source;
		OpenGlb = openGlb;
		Options = options;
	}

	/// <summary>The name: the one given with a stream, else the file name of <see cref="Source"/> or its resource name.</summary>
	public string Name { get; }

	/// <summary>The URI the model is loaded from; <see langword="null"/> for a model from a stream.</summary>
	public Uri Source { get; }

	/// <summary>Where the model stands in the scene: its own space to the scene's. The default is the identity.</summary>
	public Matrix4x4 Transform
	{
		get
		{
			lock (_gate)
			{
				return _transform;
			}
		}
		set
		{
			lock (_gate)
			{
				_transform = value;
			}
		}
	}

	/// <summary>
	/// The name of the animation clip the model plays, over and over; <see langword="null"/> (the default) for none. A name the
	/// model does not have plays nothing: <see cref="AnimationNames"/> lists the ones it has. It may be set before the model is
	/// loaded.
	/// </summary>
	public string AnimationClip
	{
		get
		{
			lock (_gate)
			{
				return _animationClip;
			}
		}
		set
		{
			lock (_gate)
			{
				_animationClip = value;
			}
		}
	}

	/// <summary>The names of the model's animation clips, in the order of the file; empty until the model is loaded. A clip
	/// without a name is left out.</summary>
	public IReadOnlyList<string> AnimationNames
	{
		get
		{
			lock (_gate)
			{
				return _animationNames;
			}
		}
	}

	/// <summary>Whether the model is on the GPU now: false until it is loaded, and again after the device was lost.</summary>
	public bool IsLoaded => Model is not null;

	/// <summary>
	/// The library's model; <see langword="null"/> until it is loaded and after the device was lost. The scene owns it: do not
	/// dispose it. After a device loss it is another object, so change its materials in
	/// <see cref="ModelSceneRenderer.ModelLoaded"/>, which is raised for each.
	/// </summary>
	public Model Model
	{
		get
		{
			lock (_gate)
			{
				return _model;
			}
		}
	}

	/// <summary>Opens the model as one GLB.</summary>
	internal Func<CancellationToken, Task<Stream>> OpenGlb { get; }

	/// <summary>The options the model is loaded with, every time.</summary>
	internal ModelLoadOptions Options { get; }

	/// <summary>Whether the first clip plays while <see cref="AnimationClip"/> is null (ModelView.AutoPlay). It needs no name.</summary>
	internal volatile bool PlayFirstClip;

	/// <summary>Whether the scene still waits for this model: added, and neither loaded nor failed. Guarded by the scene.</summary>
	internal bool IsPending { get; set; } = true;

	/// <summary>Frame thread. The model is on the GPU.</summary>
	/// <param name="model">The library's model.</param>
	internal void SetLoaded(Model model)
	{
		_instance = model.CreateInstance();
		_playingClip = -1;
		lock (_gate)
		{
			_model = model;
			_animationNames = model.AnimationNames.Where(static name => !string.IsNullOrEmpty(name)).ToArray();
		}
	}

	/// <summary>The model is gone from the GPU, or is about to be. The names of its clips stay.</summary>
	/// <returns>The library's model it had, or null.</returns>
	internal Model TakeModel()
	{
		lock (_gate)
		{
			var model = _model;
			_model = null;
			return model;
		}
	}

	/// <summary>Frame thread. The placed instance to draw, playing the clip that is asked for; null when not loaded.</summary>
	/// <returns>The instance, or null.</returns>
	internal ModelInstance Prepare()
	{
		Model model;
		string clip;
		Matrix4x4 transform;
		lock (_gate)
		{
			(model, clip, transform) = (_model, _animationClip, _transform);
		}

		if (model is null || _instance is null || !ReferenceEquals(_instance.Model, model))
		{
			return null;
		}

		_instance.World = transform;
		var wanted = clip is not null ? model.FindAnimation(clip) : PlayFirstClip && model.Animations.Count > 0 ? 0 : -1;
		if (wanted != _playingClip)
		{
			if (wanted >= 0)
			{
				_instance.Animation.Play(wanted);
			}
			else
			{
				_instance.Animation.Stop();
			}

			_playingClip = wanted;
		}

		return _instance;
	}
}
