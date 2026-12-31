using System;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Windows.UI;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// Shows a glTF model: set <see cref="Source"/>, and the element loads the model, frames it, plays its first clip and lets the
/// pointer turn it. Inside is a <see cref="WebGpuRenderView"/> with a <see cref="ModelSceneRenderer"/>.
/// </summary>
/// <remarks>
/// <code>
/// &lt;g:ModelView Source="embedded://./(assembly).Assets.chest.glb" AutoOrbit="True" /&gt;
/// </code>
/// <para>
/// It needs a size, as every view does. <see cref="Scene"/> is the way to more: other models, the sun, the sky.
/// <see cref="RenderView"/> is the way to the frame driver: set <c>OnDemand</c> there for a model that does not move, and the
/// element asks for a frame whenever the pointer or one of its properties changes the picture.
/// </para>
/// </remarks>
[Bindable]
public sealed partial class ModelView : Control
{
	private readonly DispatcherQueue _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
	private readonly OrbitInput _orbitInput;
	private readonly TextBlock _deviceUnavailable;
	private SceneModel _model;
	private bool _isFramed;
	private bool _hasDevice;

	/// <summary>Creates the element.</summary>
	/// <exception cref="PlatformNotSupportedException">This platform has no <see cref="WebGpuRenderView"/>.</exception>
	public ModelView()
	{
		IsTabStop = false;

		Scene = new ModelSceneRenderer();
		Scene.ModelLoaded += OnSceneModelLoaded;
		Scene.ModelFailed += OnSceneModelFailed;

		RenderView = new WebGpuRenderView { ClearColor = ClearColor, Renderer = Scene };
		RenderView.DeviceReady += OnDeviceReady;
		RenderView.DeviceLost += OnDeviceLost;

		_deviceUnavailable = new TextBlock
		{
			Text = DeviceUnavailableText,
			TextWrapping = TextWrapping.Wrap,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Visibility = Visibility.Collapsed,
		};

		_orbitInput = new OrbitInput(RenderView, Scene.Orbit);
		_orbitInput.Changed += (_, _) => RenderView.Invalidate();
		Unloaded += OnUnloaded;

		Template = new ControlTemplate(CreateContent);
	}

	/// <summary>Identifies the <see cref="Source"/> dependency property.</summary>
	public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
		nameof(Source), typeof(Uri), typeof(ModelView),
		new PropertyMetadata(null, static (o, e) => ((ModelView)o).OnSourceChanged(e.NewValue as Uri)));

	/// <summary>
	/// The model: an <c>embedded://</c> or <c>ms-appx:///</c> URI of a .glb, a .gltf or a .gltfjson. A new one replaces the model
	/// and frames it. When it cannot be loaded, <see cref="ModelFailed"/> says why and the element shows none.
	/// </summary>
	public Uri Source
	{
		get => (Uri)GetValue(SourceProperty);
		set => SetValue(SourceProperty, value);
	}

	/// <summary>Identifies the <see cref="AnimationClip"/> dependency property.</summary>
	public static readonly DependencyProperty AnimationClipProperty = DependencyProperty.Register(
		nameof(AnimationClip), typeof(string), typeof(ModelView),
		new PropertyMetadata(null, static (o, _) => ((ModelView)o).UpdateAnimation()));

	/// <summary>
	/// The name of the animation clip the model plays, over and over. <see langword="null"/>, the default: its first clip when
	/// <see cref="AutoPlay"/> is true, else none.
	/// </summary>
	public string AnimationClip
	{
		get => (string)GetValue(AnimationClipProperty);
		set => SetValue(AnimationClipProperty, value);
	}

	/// <summary>Identifies the <see cref="AutoPlay"/> dependency property.</summary>
	public static readonly DependencyProperty AutoPlayProperty = DependencyProperty.Register(
		nameof(AutoPlay), typeof(bool), typeof(ModelView),
		new PropertyMetadata(true, static (o, _) => ((ModelView)o).UpdateAnimation()));

	/// <summary>Whether the model's first clip plays while <see cref="AnimationClip"/> is null; the default is true.</summary>
	public bool AutoPlay
	{
		get => (bool)GetValue(AutoPlayProperty);
		set => SetValue(AutoPlayProperty, value);
	}

	/// <summary>Identifies the <see cref="AutoOrbit"/> dependency property.</summary>
	public static readonly DependencyProperty AutoOrbitProperty = DependencyProperty.Register(
		nameof(AutoOrbit), typeof(bool), typeof(ModelView),
		new PropertyMetadata(false, static (o, e) => ((ModelView)o).OnAutoOrbitChanged((bool)e.NewValue)));

	/// <summary>
	/// Whether the camera turns round the model by itself, until the pointer first turns or moves it; the default is false.
	/// </summary>
	public bool AutoOrbit
	{
		get => (bool)GetValue(AutoOrbitProperty);
		set => SetValue(AutoOrbitProperty, value);
	}

	/// <summary>Identifies the <see cref="IsOrbitEnabled"/> dependency property.</summary>
	public static readonly DependencyProperty IsOrbitEnabledProperty = DependencyProperty.Register(
		nameof(IsOrbitEnabled), typeof(bool), typeof(ModelView),
		new PropertyMetadata(true, static (o, e) => ((ModelView)o)._orbitInput.IsEnabled = (bool)e.NewValue));

	/// <summary>Whether the pointer, the wheel and two fingers move the camera; the default is true.</summary>
	public bool IsOrbitEnabled
	{
		get => (bool)GetValue(IsOrbitEnabledProperty);
		set => SetValue(IsOrbitEnabledProperty, value);
	}

	/// <summary>Identifies the <see cref="ClearColor"/> dependency property.</summary>
	public static readonly DependencyProperty ClearColorProperty = DependencyProperty.Register(
		nameof(ClearColor), typeof(Color), typeof(ModelView),
		new PropertyMetadata(Colors.Transparent, static (o, e) => ((ModelView)o).RenderView.ClearColor = (Color)e.NewValue));

	/// <summary>
	/// The colour behind the model; the default is transparent, which shows what is behind the element. A sky
	/// (<see cref="ModelSceneRenderer.ShowSky"/> of <see cref="Scene"/>, off by default) or a skybox covers it.
	/// </summary>
	public Color ClearColor
	{
		get => (Color)GetValue(ClearColorProperty);
		set => SetValue(ClearColorProperty, value);
	}

	/// <summary>Identifies the <see cref="DeviceUnavailableText"/> dependency property.</summary>
	public static readonly DependencyProperty DeviceUnavailableTextProperty = DependencyProperty.Register(
		nameof(DeviceUnavailableText), typeof(string), typeof(ModelView),
		new PropertyMetadata("3D graphics are not available on this device.", static (o, e) => ((ModelView)o)._deviceUnavailable.Text = e.NewValue as string ?? string.Empty));

	/// <summary>The text shown in place of the model where no GPU device can be created. The default is one English sentence.</summary>
	public string DeviceUnavailableText
	{
		get => (string)GetValue(DeviceUnavailableTextProperty);
		set => SetValue(DeviceUnavailableTextProperty, value);
	}

	/// <summary>Identifies the read-only <see cref="IsModelLoaded"/> dependency property.</summary>
	public static readonly DependencyProperty IsModelLoadedProperty = DependencyProperty.Register(
		nameof(IsModelLoaded), typeof(bool), typeof(ModelView), new PropertyMetadata(false));

	/// <summary>Whether the model of <see cref="Source"/> is loaded and shown now.</summary>
	public bool IsModelLoaded
	{
		get => (bool)GetValue(IsModelLoadedProperty);
		private set => SetValue(IsModelLoadedProperty, value);
	}

	/// <summary>The scene: for more than the one model, the sun, the sky, the camera. The model of <see cref="Source"/> is one of
	/// its models.</summary>
	public ModelSceneRenderer Scene { get; }

	/// <summary>The view inside, for its frame driver, its device options and its state. Its renderer is <see cref="Scene"/>;
	/// leave that as it is.</summary>
	public WebGpuRenderView RenderView { get; }

	/// <summary>The model of <see cref="Source"/> is loaded. Raised on the user-interface thread, and again when the model was
	/// loaded once more after its device was lost.</summary>
	public event EventHandler ModelLoaded;

	/// <summary>The model of <see cref="Source"/> could not be loaded. Raised on the user-interface thread.</summary>
	public event EventHandler<SceneModelEventArgs> ModelFailed;

	// The element's own template: the view, and over it the text for a machine without a device.
	private UIElement CreateContent()
	{
		(RenderView.Parent as Panel)?.Children.Remove(RenderView);
		(_deviceUnavailable.Parent as Panel)?.Children.Remove(_deviceUnavailable);
		return new Grid { Children = { RenderView, _deviceUnavailable } };
	}

	private void OnSourceChanged(Uri source)
	{
		if (_model is not null)
		{
			Scene.RemoveModel(_model);
			_model = null;
		}

		IsModelLoaded = false;
		_isFramed = false;
		if (source is not null)
		{
			_model = Scene.AddModel(source);
			UpdateAnimation();
		}
	}

	private void UpdateAnimation()
	{
		if (_model is not null)
		{
			_model.AnimationClip = AnimationClip;
			_model.PlayFirstClip = AutoPlay;
			RenderView.Invalidate();
		}
	}

	private void OnAutoOrbitChanged(bool autoOrbit)
	{
		Scene.Orbit.SetAutoOrbit(autoOrbit);
		RenderView.Invalidate();
	}

	// The scene's and the view's events come on the thread that runs the frames.
	private void OnSceneModelLoaded(object sender, SceneModelEventArgs e) => RunOnUIThread(() =>
	{
		if (!ReferenceEquals(e.Model, _model) || !e.Model.IsLoaded)
		{
			return;
		}

		// Once for a source: a model that comes back after a lost device keeps the camera where it was.
		if (!_isFramed)
		{
			_isFramed = true;
			Scene.FrameAll();
		}

		IsModelLoaded = true;
		ModelLoaded?.Invoke(this, EventArgs.Empty);
	});

	private void OnSceneModelFailed(object sender, SceneModelEventArgs e) => RunOnUIThread(() =>
	{
		if (e.Model is null || !ReferenceEquals(e.Model, _model))
		{
			return;
		}

		if (ModelFailed is { } failed)
		{
			failed(this, e);
		}
		else
		{
			Trace.TraceWarning($"{nameof(ModelView)}: [{e.Model.Source}] could not be loaded, and nothing handles {nameof(ModelFailed)}: {e.Error.Message}");
		}
	});

	private void OnDeviceReady(object sender, WebGpuDeviceReadyEventArgs e) => RunOnUIThread(() =>
	{
		_hasDevice = true;
		_deviceUnavailable.Visibility = Visibility.Collapsed;
	});

	private void OnDeviceLost(object sender, WebGpuDeviceLostEventArgs e) => RunOnUIThread(() =>
	{
		// The view says "lost" for a device that it had, and will replace, and for one that it could not create.
		if (!_hasDevice)
		{
			_deviceUnavailable.Visibility = Visibility.Visible;
		}

		_hasDevice = false;
		IsModelLoaded = false;
	});

	// A view that is loaded again tries again to create a device.
	private void OnUnloaded(object sender, RoutedEventArgs e) => _deviceUnavailable.Visibility = Visibility.Collapsed;

	private void RunOnUIThread(Action action)
	{
		if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
		{
			action();
		}
		else
		{
			_dispatcherQueue.TryEnqueue(() => action());
		}
	}
}
