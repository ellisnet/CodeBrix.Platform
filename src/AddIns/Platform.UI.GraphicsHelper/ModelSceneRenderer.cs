using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Graphics3D;
using CodeBrix.Platform.UI.Graphics.Internal;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// A scene of glTF models in a <see cref="WebGpuRenderView"/>: add models from application assets or streams, place them, play
/// their clips, and look at them with an orbit camera, in the light of a sun and, if wanted, under a sky. The scene remembers what was added, so it is
/// complete again after the view's device was replaced, with no code in the application.
/// </summary>
/// <remarks>
/// <para>
/// <b>Loading.</b> A model is read, and a model of several files is packed into one, on a background thread. The library then
/// puts it on the GPU at the start of a frame, on the thread that runs the frames, because a device takes one thread at a time.
/// Loading starts when the view has a device.
/// </para>
/// <para>
/// <b>Threads.</b> <see cref="AddModel(Uri, ModelLoadOptions)"/>, <see cref="RemoveModel"/>, <see cref="FrameAll"/>, the sun and
/// the sky may be used from any thread and take effect at the next frame. <see cref="Orbit"/> is read by every frame: change it
/// on the thread that runs them. The events are raised on that thread too, which is the user-interface thread unless the view's
/// driver is Manual.
/// </para>
/// <para>
/// <b>OnDemand.</b> Adding, removing and loading ask an OnDemand view for a frame, as do the scene's own properties. After
/// changing a <see cref="SceneModel"/> or <see cref="Orbit"/>, call the view's <see cref="WebGpuRenderView.Invalidate"/>.
/// </para>
/// </remarks>
public class ModelSceneRenderer : GraphicsSceneRenderer
{
	private readonly object _gate = new();
	private readonly Camera _camera = new();
	private readonly ConcurrentQueue<Arrival> _arrivals = new();
	private readonly ConcurrentQueue<Model> _removed = new();
	private readonly List<ModelInstance> _instances = new();

	// Guarded by _gate. The array is replaced, never changed: Models hands it out.
	private SceneModel[] _models = Array.Empty<SceneModel>();
	private CancellationTokenSource _loading;
	private int _generation;
	private Vector3 _sunDirection = Vector3.Normalize(new SceneLighting().LightDirection);
	private bool _showSky;
	private Uri _skybox;
	private int _skyboxVersion;
	private bool _frameAll;

	// The frame thread's own state.
	private ModelRenderer _renderer;
	private SkyboxRenderer _background;
	private SceneLighting _lighting;
	private EnvironmentMap _sky;
	private Vector3 _skySunDirection;
	private EnvironmentMap _picture;
	private int _pictureVersion;

	/// <summary>Creates an empty scene. Set it as a view's <see cref="WebGpuRenderView.Renderer"/> before the view is loaded.</summary>
	public ModelSceneRenderer()
	{
		Orbit = new OrbitController();
		Orbit.SetAutoOrbit(false);
	}

	/// <summary>
	/// Adds a model from an application asset. A failure - a missing file or resource, a file that is not a model, a scheme that
	/// is not supported - is reported by <see cref="ModelFailed"/>; it is not thrown here.
	/// </summary>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI of a .glb or a .gltf (side files are found beside it)
	/// or a .gltfjson.</param>
	/// <param name="options">How the library loads it, or null for its defaults. Used for every load, so leave
	/// <see cref="ModelLoadOptions.TextureCache"/> empty: its textures belong to one device.</param>
	/// <returns>The model, which can be placed at once.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
	public SceneModel AddModel(Uri source, ModelLoadOptions options = null)
	{
		ArgumentNullException.ThrowIfNull(source);
		var name = AssetUri.GetFileName(source);
		return Add(new SceneModel(name, source, token => GraphicsAssets.OpenModelAsGlbAsync(source, token), options ?? new ModelLoadOptions { Label = name }));
	}

	/// <summary>
	/// Adds a model from a stream: a .glb from anywhere, with everything inside. A failure is reported by <see cref="ModelFailed"/>.
	/// </summary>
	/// <param name="name">A name for it, <see cref="SceneModel.Name"/>.</param>
	/// <param name="open">Opens the stream. It is called on a background thread, for every load: again after the device was
	/// replaced. The scene reads the stream to its end and disposes it; it need not be able to seek.</param>
	/// <param name="options">How the library loads it, or null for its defaults. Used for every load, so leave
	/// <see cref="ModelLoadOptions.TextureCache"/> empty: its textures belong to one device.</param>
	/// <returns>The model, which can be placed at once.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="open"/> is null.</exception>
	public SceneModel AddModel(string name, Func<Stream> open, ModelLoadOptions options = null)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(open);
		return Add(new SceneModel(name, null, OpenAsync, options ?? new ModelLoadOptions { Label = name }));

		async Task<Stream> OpenAsync(CancellationToken token)
		{
			using var stream = open() ?? throw new InvalidOperationException($"The function that opens the model '{name}' returned null.");
			return await AssetStreams.CopyToMemoryAsync(stream, token).ConfigureAwait(false);
		}
	}

	/// <summary>Takes a model out of the scene. Its GPU resources are released at the next frame.</summary>
	/// <param name="model">The model.</param>
	/// <returns>True when it was in the scene.</returns>
	public bool RemoveModel(SceneModel model)
	{
		lock (_gate)
		{
			if (model is null || Array.IndexOf(_models, model) < 0)
			{
				return false;
			}

			_models = _models.Where(m => !ReferenceEquals(m, model)).ToArray();
			model.IsPending = false;
			if (model.TakeModel() is { } loaded)
			{
				_removed.Enqueue(loaded);
			}
		}

		RequestFrame();
		return true;
	}

	/// <summary>The models of the scene, in the order they were added. The list does not change: ask again after adding or
	/// removing.</summary>
	public IReadOnlyList<SceneModel> Models
	{
		get
		{
			lock (_gate)
			{
				return Array.AsReadOnly(_models);
			}
		}
	}

	/// <summary>
	/// The camera's controller: the target it looks at, its angles and its distance. <see cref="FrameAll"/> sets it to see every
	/// model. It does not turn by itself until <c>Orbit.SetAutoOrbit(true)</c>. <see cref="OrbitInput"/> drives it with the
	/// pointer; every frame applies it.
	/// </summary>
	public OrbitController Orbit { get; }

	/// <summary>
	/// Aims the camera at the middle of all models, far enough to see each of them whole in every pose of its clips, and sets the
	/// controller's distance limits to match. The angles stay. It takes effect at the first frame in which no added model is
	/// still loading, so it can be called right after the models were added.
	/// </summary>
	public void FrameAll()
	{
		lock (_gate)
		{
			_frameAll = true;
		}

		RequestFrame();
	}

	/// <summary>
	/// The direction the sunlight travels, away from the sun; kept with length 1. The default is the library's. The sky is made
	/// again for a new direction, which takes the GPU some milliseconds: do not change it in every frame.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or not finite.</exception>
	public Vector3 SunDirection
	{
		get
		{
			lock (_gate)
			{
				return _sunDirection;
			}
		}
		set
		{
			var length = value.Length();
			if (!float.IsFinite(length) || length == 0)
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The direction of the sun must be finite and not zero.");
			}

			lock (_gate)
			{
				_sunDirection = value / length;
			}

			RequestFrame();
		}
	}

	/// <summary>
	/// Whether the library's procedural sky is drawn behind the models; the default is false, and the view's clear colour shows
	/// there. The sky lights the models either way.
	/// </summary>
	public bool ShowSky
	{
		get
		{
			lock (_gate)
			{
				return _showSky;
			}
		}
		set
		{
			lock (_gate)
			{
				_showSky = value;
			}

			RequestFrame();
		}
	}

	/// <summary>
	/// A picture of the surroundings, an equirectangular panorama (twice as wide as high: Radiance .hdr, JPEG XL, or an ordinary
	/// picture) as an <c>embedded://</c> or <c>ms-appx:///</c> URI. It is drawn behind the models and lights them, in place of the
	/// procedural sky, whatever <see cref="ShowSky"/> says. <see langword="null"/> (the default) for none. When it cannot be
	/// loaded, <see cref="ModelFailed"/> is raised with a null model, and what was shown before stays.
	/// </summary>
	public Uri Skybox
	{
		get
		{
			lock (_gate)
			{
				return _skybox;
			}
		}
		set
		{
			lock (_gate)
			{
				if (Equals(_skybox, value))
				{
					return;
				}

				_skybox = value;
				_skyboxVersion++;
				StartSkyboxLoad();
			}

			RequestFrame();
		}
	}

	/// <summary>A model is on the GPU: raised for every load, so again after the device was replaced.</summary>
	public event EventHandler<SceneModelEventArgs> ModelLoaded;

	/// <summary>A model could not be loaded; <see cref="SceneModelEventArgs.Error"/> says why. The model stays in the scene and is
	/// tried again with the next device. Raised with a null model for the picture of <see cref="Skybox"/>.</summary>
	public event EventHandler<SceneModelEventArgs> ModelFailed;

	/// <inheritdoc/>
	/// <remarks>Starts loading every model of the scene. An override calls it.</remarks>
	protected override void OnLoad(GraphicsContext graphics)
	{
		_renderer = graphics.CreateModelRenderer();
		_background = graphics.CreateSkyboxRenderer();
		_lighting = new SceneLighting();
		lock (_gate)
		{
			_loading = new CancellationTokenSource();
			foreach (var model in _models)
			{
				StartLoad(model);
			}

			StartSkyboxLoad();
		}
	}

	/// <inheritdoc/>
	/// <remarks>Draws the models, the background, then what is translucent, in one pass that keeps the view's clear colour. An
	/// override calls it, and may open more passes on the frame before or after.</remarks>
	protected override void OnDraw(GraphicsFrame frame, float deltaSeconds)
	{
		ArgumentNullException.ThrowIfNull(frame);
		while (_removed.TryDequeue(out var removed))
		{
			_renderer.Forget(removed);
			removed.Dispose();
		}

		TakeArrivals();

		SceneModel[] models;
		Vector3 sunDirection;
		bool showSky;
		lock (_gate)
		{
			(models, sunDirection, showSky) = (_models, _sunDirection, _showSky);
		}

		_instances.Clear();
		foreach (var model in models)
		{
			if (model.Prepare() is { } instance)
			{
				_instances.Add(instance);
				if (instance.HasAnimationPlayer)
				{
					instance.Animation.Update(deltaSeconds);
				}
			}
		}

		var target = frame.Target;
		MoveCamera(target.AspectRatio, target.Height, deltaSeconds);

		_lighting.LightDirection = sunDirection;
		_lighting.Environment = GetEnvironment(sunDirection);

		using var pass = frame.BeginRenderPass(null);
		_renderer.Begin(pass, _camera, _lighting);
		foreach (var instance in _instances)
		{
			_renderer.Draw(instance);
		}

		_renderer.EndOpaque();
		if (showSky || _picture is not null)
		{
			_background.Draw(pass, _camera, _lighting);
		}

		_renderer.EndBlended();
	}

	/// <inheritdoc/>
	/// <remarks>Forgets everything that was on the device; the scene stays, and the next <see cref="OnLoad"/> loads it again. An
	/// override calls it.</remarks>
	protected override void OnUnload(string reason)
	{
		lock (_gate)
		{
			_generation++;
			_loading?.Cancel();
			_loading = null;
			foreach (var model in _models)
			{
				model.TakeModel();
				model.IsPending = true;
			}
		}

		while (_arrivals.TryDequeue(out var arrival))
		{
			arrival.Content?.Dispose();
		}

		// The base class disposes the context, and with it every resource below.
		_removed.Clear();
		_instances.Clear();
		_renderer = null;
		_background = null;
		_lighting = null;
		_sky = null;
		_picture = null;
	}

	private SceneModel Add(SceneModel model)
	{
		lock (_gate)
		{
			_models = [.. _models, model];
			StartLoad(model);
		}

		return model;
	}

	// Under _gate. Without a device it does nothing: OnLoad starts the loads that wait.
	private void StartLoad(SceneModel model)
	{
		if (_loading is not { } loading)
		{
			return;
		}

		model.IsPending = true;
		Read(new Arrival { Generation = _generation, Model = model }, model.OpenGlb, loading.Token);
	}

	// Under _gate.
	private void StartSkyboxLoad()
	{
		if (_loading is { } loading && _skybox is { } skybox)
		{
			Read(new Arrival { Generation = _generation, SkyboxVersion = _skyboxVersion }, token => GraphicsAssets.OpenAsync(skybox, token), loading.Token);
		}
	}

	private void Read(Arrival arrival, Func<CancellationToken, Task<Stream>> open, CancellationToken token) =>
		_ = Task.Run(
			async () =>
			{
				try
				{
					arrival.Content = await open(token).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (token.IsCancellationRequested)
				{
					return;
				}
				catch (Exception e)
				{
					arrival.Error = e;
				}

				_arrivals.Enqueue(arrival);
				RequestFrame();
			},
			CancellationToken.None);

	// Frame thread, before any pass of the frame is open.
	private void TakeArrivals()
	{
		while (_arrivals.TryDequeue(out var arrival))
		{
			using var content = arrival.Content;
			if (!IsWanted(arrival))
			{
				continue;
			}

			var error = arrival.Error;
			if (error is null)
			{
				try
				{
					if (arrival.Model is { } model)
					{
						var loaded = Graphics.LoadModel(content, null, model.Options);
						lock (_gate)
						{
							if (Array.IndexOf(_models, model) < 0)
							{
								// Removed while it was loading (another thread under the Manual driver).
								loaded.Dispose();
								continue;
							}

							model.SetLoaded(loaded);
						}
					}
					else
					{
						var picture = Graphics.CreateEnvironment(content);
						_picture?.Dispose();
						_picture = picture;
						_pictureVersion = arrival.SkyboxVersion;
					}
				}
				catch (Exception e) when (e is not OutOfMemoryException)
				{
					error = e;
				}
			}

			if (arrival.Model is not null)
			{
				lock (_gate)
				{
					arrival.Model.IsPending = false;
				}
			}

			if (error is null)
			{
				if (arrival.Model is not null)
				{
					ModelLoaded?.Invoke(this, new SceneModelEventArgs(arrival.Model, null));
				}
			}
			else if (ModelFailed is { } failed)
			{
				failed(this, new SceneModelEventArgs(arrival.Model, error));
			}
			else
			{
				Trace.TraceWarning($"{nameof(ModelSceneRenderer)}: {arrival.Model?.Name ?? "the skybox"} could not be loaded, and nothing handles {nameof(ModelFailed)}: {error.Message}");
			}
		}
	}

	private bool IsWanted(Arrival arrival)
	{
		lock (_gate)
		{
			return arrival.Generation == _generation
				&& (arrival.Model is { } model ? Array.IndexOf(_models, model) >= 0 : arrival.SkyboxVersion == _skyboxVersion);
		}
	}

	// The picture of the skybox while there is one, else the procedural sky for the sun. The old picture stays until the new
	// one has arrived.
	private EnvironmentMap GetEnvironment(Vector3 sunDirection)
	{
		if (_picture is not null)
		{
			lock (_gate)
			{
				if (_skybox is not null || _pictureVersion == _skyboxVersion)
				{
					return _picture;
				}
			}

			_picture.Dispose();
			_picture = null;
		}

		if (_sky is null || _skySunDirection != sunDirection)
		{
			_sky?.Dispose();
			_sky = null;
			_sky = Graphics.CreateProceduralSky(new ProceduralSkyOptions { SunDirection = sunDirection });
			_skySunDirection = sunDirection;
		}

		return _sky;
	}

	private void MoveCamera(float aspectRatio, int height, float deltaSeconds)
	{
		var hasBounds = TryGetBounds(out var min, out var max);
		lock (_gate)
		{
			if (_frameAll && hasBounds && !_models.Any(static model => model.IsPending))
			{
				_frameAll = false;

				// The controller keeps the near plane out of the box, so a small model needs a near one.
				_camera.NearPlane = Math.Max(((max - min) * 0.5f).Length() * 0.01f, 1e-6f);
				Orbit.FrameBox(min, max, _camera, aspectRatio);
			}
		}

		Orbit.Update(deltaSeconds);
		Orbit.SetViewport(_camera, height);
		Orbit.Apply(_camera);

		// The planes follow the scene, so that nothing of it is cut off at any distance and the depth stays precise.
		var farthest = Orbit.Orbit.Distance;
		if (hasBounds)
		{
			farthest = Math.Max(farthest, Vector3.Distance(_camera.Position, (min + max) * 0.5f) + ((max - min) * 0.5f).Length());
		}

		_camera.FarPlane = farthest * 1.5f;
		_camera.NearPlane = _camera.FarPlane * 0.0005f;
	}

	// The box around every loaded model where it stands, in every pose of its clips.
	private bool TryGetBounds(out Vector3 min, out Vector3 max)
	{
		min = new Vector3(float.PositiveInfinity);
		max = new Vector3(float.NegativeInfinity);
		foreach (var instance in _instances)
		{
			var (low, high) = (instance.Model.CullingBoundsMin, instance.Model.CullingBoundsMax);
			for (var corner = 0; corner < 8; corner++)
			{
				var point = Vector3.Transform(
					new Vector3((corner & 1) == 0 ? low.X : high.X, (corner & 2) == 0 ? low.Y : high.Y, (corner & 4) == 0 ? low.Z : high.Z),
					instance.World);
				min = Vector3.Min(min, point);
				max = Vector3.Max(max, point);
			}
		}

		return float.IsFinite((max - min).Length());
	}

	/// <summary>What a background read brings to the frame thread: a model, or the picture of the skybox.</summary>
	private sealed class Arrival
	{
		/// <summary>The device generation the read was started for.</summary>
		internal int Generation { get; init; }

		/// <summary>The model, or null for the skybox.</summary>
		internal SceneModel Model { get; init; }

		/// <summary>Which value of the skybox property this is, when it is one.</summary>
		internal int SkyboxVersion { get; init; }

		/// <summary>What was read, or null after an error.</summary>
		internal Stream Content { get; set; }

		/// <summary>Why it could not be read, or null.</summary>
		internal Exception Error { get; set; }
	}
}
