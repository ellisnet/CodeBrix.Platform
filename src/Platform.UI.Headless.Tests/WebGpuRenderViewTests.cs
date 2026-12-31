#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Extensions;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.Platform.UI.Graphics.Contracts;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.Platform.UI.Xaml.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using Windows.Foundation;
using Xunit;
using WebGpuRenderPath = CodeBrix.Platform.UI.Graphics.WebGpuRenderPath;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// <see cref="WebGpuRenderView"/> as every platform gets it: the element of the framework's Graphics Core over the provider
/// contract, with no GPU. A stand-in provider shows that each public member of the view reaches the provider, and that
/// what the provider says reaches the application; the desktop's own provider has its suite in
/// src/AddIns/Platform.UI.Graphics.Tests.
/// </summary>
public unsafe class WebGpuRenderViewTests
{
	private static readonly PropertyInfo _renderCallback =
		typeof(GfxCanvasVisualBase).GetProperty("RenderCallback", BindingFlags.NonPublic | BindingFlags.Instance)
		?? throw new InvalidOperationException("GfxCanvasVisualBase no longer has a RenderCallback.");

	static WebGpuRenderViewTests() =>
		//The Application type registers the canvas visual when it is first used; no application starts here.
		RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);

	[Fact]
	public void When_The_Framework_Is_Loaded_Then_The_View_And_Its_Contract_Are_In_The_Graphics_Core_Only()
	{
		//Arrange
		var core = typeof(GfxCanvasElement).Assembly;
		var desktop = Assembly.Load("CodeBrix.Platform.UI.Graphics");

		//Assert
		typeof(WebGpuRenderView).Assembly.Should().BeSameAs(core);
		typeof(WebGpuRenderViewProvider).Assembly.Should().BeSameAs(core);
		typeof(WebGpuRenderViewProvider).IsPublic.Should().BeFalse();
		//Nothing compiles against the desktop's code behind the view: the framework package has it in its runtime folder only.
		desktop.GetExportedTypes().Should().BeEmpty();
	}

	[Fact]
	public void When_The_Desktop_Half_Of_The_Framework_Has_Started_Then_A_View_Can_Be_Created_With_No_Add_In()
	{
		//Act
		var registered = ApiExtensibility.IsRegistered<WebGpuRenderViewProvider>();
		var view = new WebGpuRenderView();

		//Assert
		registered.Should().BeTrue();
		view.Provider.GetType().Assembly.GetName().Name.Should().Be("CodeBrix.Platform.UI.Graphics");
		view.IsDeviceReady.Should().BeFalse();
	}

	[Fact]
	public void When_No_Provider_Is_Registered_Then_Creating_The_View_Says_That_The_Platform_Does_Not_Support_It()
	{
		//Arrange
		Action act = () => WithRegistration(typeof(WebGpuRenderViewProvider), null, () => new WebGpuRenderView());

		//Assert
		act.Should().Throw<PlatformNotSupportedException>().Which.Message.Should().Be("This platform does not support WebGpuRenderView.");
	}

	[Fact]
	public void When_A_View_Is_Created_Then_Its_Provider_Belongs_To_It_And_Stays()
	{
		//Act
		var (view, provider) = NewView();
		var (other, others) = NewView();

		//Assert
		provider.Host.Should().BeSameAs(view);
		others.Host.Should().BeSameAs(other);
		view.Provider.Should().BeSameAs(provider);
		provider.Calls.Should().BeEmpty(); //nothing touches a device yet
	}

	[Fact]
	public void When_The_State_Is_Read_Then_It_Is_The_Providers()
	{
		//Arrange
		var (view, provider) = NewView();
		provider.Path = WebGpuRenderPath.DirectSurface;
		provider.Ready = true;
		provider.Info = NewDeviceInfo();
		provider.SetPixelSize(320, 200);
		provider.InTheOpen = true;

		//Assert
		view.RenderPath.Should().Be(WebGpuRenderPath.DirectSurface);
		view.IsDeviceReady.Should().BeTrue();
		ReferenceEquals(view.DeviceInfo, provider.Info).Should().BeTrue();
		view.TextureWidth.Should().Be(320);
		view.TextureHeight.Should().Be(200);
		view.PreferredFormat.Should().Be(StandInProvider.TheFormat);
		view.Format.Should().Be(StandInProvider.TheFormat);
		(view.GetViewHandoff() == provider.ViewHandoff).Should().BeTrue();
		(view.GetDeviceHandoff() == provider.DeviceHandoff).Should().BeTrue();
	}

	[Fact]
	public void When_The_View_Is_Used_As_A_Device_Source_And_A_Texture_Target_Then_Every_Member_Is_The_Providers()
	{
		//Arrange
		var (view, provider) = NewView();
		provider.InTheOpen = true;
		IWebGpuDeviceSource source = view;
		IWebGpuTextureTarget target = view;

		//Act
		var encoder = target.BeginWebGpuPass();
		target.EndWebGpuPass();

		//Assert
		(source.Instance == provider.Instance && !source.Instance.IsNull).Should().BeTrue();
		(source.Adapter == provider.Adapter && !source.Adapter.IsNull).Should().BeTrue();
		(source.Device == provider.Device && !source.Device.IsNull).Should().BeTrue();
		(source.Queue == provider.Queue && !source.Queue.IsNull).Should().BeTrue();
		source.Backend.Should().Be(BackendType.Metal);
		source.HasUncapturedErrorHandler.Should().BeTrue();
		(target.Texture == provider.Texture && !target.Texture.IsNull).Should().BeTrue();
		(target.TextureView == provider.TextureView && !target.TextureView.IsNull).Should().BeTrue();
		target.Format.Should().Be(StandInProvider.TheFormat);
		target.Width.Should().Be(11);
		target.Height.Should().Be(12);
		target.SampleCount.Should().Be(13);
		target.Usage.Should().Be(TextureUsage.StorageBinding);
		target.IsInWebGpuPass.Should().BeTrue();
		(encoder == provider.TheEncoder).Should().BeTrue();
		provider.Calls.Should().Equal("BeginWebGpuPass", "EndWebGpuPass");
	}

	[Fact]
	public void When_A_Setting_Is_Changed_Then_The_Provider_Gets_It_And_An_OnDemand_View_Renders_A_Frame()
	{
		//Arrange
		var (view, provider) = NewView();
		view.FrameDriver = WebGpuFrameDriver.OnDemand;
		view.Scheduler.Attach();
		StandInTimer.Last!.RunPosted();
		provider.Calls.Clear();
		var options = new WebGpuDeviceOptions();

		//Act
		view.DeviceOptions = options;
		StandInTimer.Last.RunPosted();
		view.RequireOwnedDevice = true;
		StandInTimer.Last.RunPosted();
		view.ClearColor = Colors.Red;
		StandInTimer.Last.RunPosted();

		//Assert
		provider.DeviceOptions.Should().BeSameAs(options);
		provider.RequireOwnedDevice.Should().BeTrue();
		provider.ClearColor.Should().Be(GfxColors.Red);
		provider.Calls.Should().Equal("OpenFrame(False)", "EndFrame(False)", "OpenFrame(False)", "EndFrame(False)", "OpenFrame(False)", "EndFrame(False)");
	}

	[Fact]
	public void When_The_Application_Runs_A_Frame_Itself_Then_The_Provider_Opens_And_Ends_It()
	{
		//Arrange
		var (view, provider) = NewView();
		view.FrameDriver = WebGpuFrameDriver.Manual;
		provider.Calls.Clear();

		//Act
		var frame = view.BeginFrame();
		view.EndFrame();
		var second = view.BeginFrame();
		second!.Dispose();
		provider.Outcome = WebGpuFrameOutcome.NotReady;
		var none = view.BeginFrame();

		//Assert
		frame.Should().BeSameAs(provider.Frame);
		(second.GetHandoff() == provider.FrameHandoff).Should().BeTrue();
		none.Should().BeNull();
		//Waiting for another thread's frame, and presented before it returns.
		provider.Calls.Should().Equal("OpenFrame(True)", "EndFrame(False)", "OpenFrame(True)", "EndFrame(False)", "OpenFrame(True)");
	}

	[Fact]
	public void When_A_Built_In_Driver_Runs_A_Frame_Then_The_Renderer_And_The_Event_Get_The_Providers_Frame()
	{
		//Arrange
		var (view, provider) = NewView();
		var renderer = new RecordingRenderer(provider.Calls);
		view.Renderer = renderer;
		WebGpuFrame? rendered = null;
		view.Render += (_, e) =>
		{
			provider.Calls.Add("Render");
			rendered = e.Frame;
		};

		//Act: the Continuous driver, whose frame may be shown during the next one
		view.Scheduler.Attach();
		StandInTimer.Last!.RunPosted();

		//Assert
		rendered.Should().BeSameAs(provider.Frame);
		renderer.Frame.Should().BeSameAs(provider.Frame);
		provider.Calls.Should().Equal("OpenFrame(False)", "renderer.OnRender", "Render", "EndFrame(True)");
	}

	[Fact]
	public void When_Continuous_Ticking_Stops_Then_The_Provider_Presents_The_Frame_It_Left_Pending()
	{
		//Arrange
		var (view, provider) = NewView();

		//Act
		view.IsPaused = true;
		view.IsPaused = false;
		view.FrameDriver = WebGpuFrameDriver.Manual;
		view.FrameDriver = WebGpuFrameDriver.OnDemand;

		//Assert: once for the pause, once for leaving Continuous
		provider.Calls.Should().Equal("FlushPendingFrame", "FlushPendingFrame");
	}

	[Fact]
	public void When_The_View_Is_Loaded_And_Unloaded_Then_The_Provider_Is_Attached_With_The_Windows_Device_And_Detached()
	{
		//Arrange
		var (view, provider) = NewView();
		var xamlRoot = PutInWindow(view);
		object? asked = null;
		var headDevice = new HeadDevice();

		//Act
		view.RaiseLoaded();
		var attached = view.Scheduler.IsAttached;
		IHeadGraphiteDevice? found = null;
		WithRegistration(typeof(IHeadGraphiteDevice), owner =>
		{
			asked = owner;
			return headDevice;
		}, () => found = provider.HeadProbe!());
		view.OnElementUnloaded();

		//Assert
		provider.Gate.MayCreate.Should().BeTrue();
		attached.Should().BeTrue();
		//The provider can take the device the window is drawn with instead of creating one.
		found.Should().BeSameAs(headDevice);
		asked.Should().BeSameAs(xamlRoot);
		view.Scheduler.IsAttached.Should().BeFalse();
		provider.Calls.Should().Equal("Attach", "FlushPendingFrame", "Detach");
	}

	[Fact]
	public void When_A_View_With_A_Size_Is_Loaded_Then_The_Provider_Gets_It_In_Pixels()
	{
		//Arrange
		var (view, provider) = NewView();
		view.Measure(new Size(40, 30));
		view.Arrange(new Rect(0, 0, 40, 30));
		PutInWindow(view);

		//Act
		view.RaiseLoaded();

		//Assert
		provider.PixelSize.Should().Be(((int)(40 * view.PixelScale), (int)(30 * view.PixelScale)));
		view.TextureWidth.Should().Be(provider.PixelSize.Width);
	}

	[Fact]
	public void When_The_Provider_Reports_A_Device_And_Its_Loss_Then_The_Renderer_And_Then_The_Event_Hear_It()
	{
		//Arrange
		var (view, provider) = NewView();
		view.Renderer = new RecordingRenderer(provider.Calls);
		provider.Info = NewDeviceInfo();
		WebGpuDeviceReadyEventArgs? ready = null;
		view.DeviceReady += (_, e) =>
		{
			provider.Calls.Add("DeviceReady");
			ready = e;
		};
		view.DeviceLost += (_, e) => provider.Calls.Add("DeviceLost:" + e.Reason);
		view.RenderPathChanged += (_, e) => provider.Calls.Add($"{e.OldPath}->{e.NewPath}");

		//Act
		provider.Host.OnRenderPathChanged(WebGpuRenderPath.None, WebGpuRenderPath.Readback);
		provider.Host.OnDeviceReady();
		provider.Host.OnDeviceLost("gone");

		//Assert
		ready!.Device.Should().BeSameAs(view);
		ReferenceEquals(ready.DeviceInfo, provider.Info).Should().BeTrue();
		provider.Calls.Should().Equal("None->Readback", "renderer.OnDeviceReady", "DeviceReady", "renderer.OnDeviceLost:gone", "DeviceLost:gone");
	}

	[Fact]
	public void When_The_Device_Of_An_OnDemand_View_Is_Lost_Then_Its_Next_Paint_Asks_The_Provider_And_Runs_One_Frame()
	{
		//Arrange
		var (view, provider) = NewView();
		view.FrameDriver = WebGpuFrameDriver.OnDemand;
		view.Scheduler.Attach();
		StandInTimer.Last!.RunPosted();
		provider.Calls.Clear();

		//Act
		Paint(view);
		StandInTimer.Last.RunPosted();
		var calm = provider.Calls.ToArray();
		provider.FrameOwed = true;
		Paint(view);
		StandInTimer.Last.RunPosted();
		Paint(view);
		StandInTimer.Last.RunPosted();

		//Assert
		calm.Should().Equal("TryRequestFrameAfterLoss");
		provider.Calls.Skip(1).Should().Equal("TryRequestFrameAfterLoss", "OpenFrame(False)", "EndFrame(False)", "TryRequestFrameAfterLoss");
	}

	[Fact]
	public void When_The_Driver_Brings_The_Next_Frame_Anyway_Then_A_Paint_Does_Not_Ask_About_A_Loss()
	{
		//Arrange
		var (view, provider) = NewView();
		provider.FrameOwed = true;

		//Act
		Paint(view);
		view.FrameDriver = WebGpuFrameDriver.Manual;
		provider.Calls.Clear();
		Paint(view);

		//Assert
		provider.Calls.Should().BeEmpty();
	}

	[Fact]
	public void When_The_Provider_Presents_A_Picture_Then_The_View_Paints_It_With_The_Overlay_Over_It_Until_It_Is_Cleared()
	{
		//Arrange
		var (view, provider) = NewView();
		view.Renderer = new RecordingRenderer(provider.Calls);
		var overlays = new List<GfxSize>();
		view.Overlay += (_, e) =>
		{
			provider.Calls.Add("Overlay");
			overlays.Add(e.Size);
			using var paint = new GfxPaint { Color = GfxColors.Blue };
			e.Canvas.DrawRect(new GfxRect(0, 0, 2, 2), paint);
		};

		//Act
		var before = Paint(view);
		provider.Host.Present(Picture(GfxColors.Lime));
		var presented = Paint(view);
		provider.Host.PresentDirect(new DirectSource(Picture(GfxColors.Red)));
		var direct = Paint(view);
		provider.Host.ClearPresented();
		var cleared = Paint(view);

		//Assert
		before.Should().Be((GfxColors.Blue, GfxColors.Transparent));
		presented.Should().Be((GfxColors.Blue, GfxColors.Lime));
		direct.Should().Be((GfxColors.Blue, GfxColors.Red));
		cleared.Should().Be((GfxColors.Blue, GfxColors.Transparent));
		overlays.Should().Equal(Enumerable.Repeat(new GfxSize(8, 8), 4));
		provider.Calls.Take(2).Should().Equal("renderer.OnOverlay", "Overlay");
		view.Surface.FramesPresented.Should().Be(2);
	}

	[Fact]
	public void When_The_Provider_Presents_To_A_Window_Surface_Then_The_View_Draws_No_Picture_And_The_Overlay_Follows()
	{
		//Arrange
		var repaints = 0;
		var surface = new WebGpuFrameSurface(() => repaints++, null);
		surface.Present(Picture(GfxColors.Lime));
		var (view, provider) = NewView();
		provider.Host.Present(Picture(GfxColors.Lime));

		//Act
		surface.PresentSurfaceFrame(repaintOverlay: false); //a picture from before would cover the window surface
		var afterFirst = repaints;
		surface.PresentSurfaceFrame(repaintOverlay: false);
		var withoutOverlay = repaints;
		surface.PresentSurfaceFrame(repaintOverlay: true);
		provider.Host.PresentSurfaceFrame();
		var painted = Paint(view);

		//Assert
		afterFirst.Should().Be(2);
		withoutOverlay.Should().Be(2);
		repaints.Should().Be(3);
		surface.FramesPresented.Should().Be(4);
		surface.HasFrame.Should().BeTrue();
		using var captured = surface.CaptureFrame();
		captured.Should().BeNull();
		painted.Should().Be((GfxColors.Transparent, GfxColors.Transparent));
		view.Surface.FramesPresented.Should().Be(2);
	}

	/// <summary>A view over a stand-in provider and a timer run by hand.</summary>
	private static (WebGpuRenderView View, StandInProvider Provider) NewView()
	{
		WebGpuRenderView view = null!;
		WithRegistration(typeof(WebGpuRenderViewProvider), owner => new StandInProvider((IWebGpuRenderEngineHost)owner),
			() => WithRegistration(typeof(IWebGpuFrameTimer), _ => new StandInTimer(), () => view = new WebGpuRenderView()));
		return (view, (StandInProvider)view.Provider);
	}

	/// <summary>Runs <paramref name="act"/> with <paramref name="builder"/> as the registration of <paramref name="contract"/>
	/// (null: none). There is no public way to change a registration, so this does it in the registry itself and puts back
	/// what was there.</summary>
	private static void WithRegistration(Type contract, Func<object, object>? builder, Action act)
	{
		var gate = Registry("_gate");
		var registrations = (Dictionary<Type, Func<object, object>>)Registry("_registrations");
		Func<object, object>? before;
		lock (gate)
		{
			registrations.Remove(contract, out before);
			if (builder is not null)
			{
				registrations[contract] = builder;
			}
		}

		try
		{
			act();
		}
		finally
		{
			lock (gate)
			{
				registrations.Remove(contract);
				if (before is not null)
				{
					registrations[contract] = before;
				}
			}
		}

		static object Registry(string field) =>
			typeof(ApiExtensibility).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
			?? throw new InvalidOperationException($"ApiExtensibility no longer has a {field}.");
	}

	/// <summary>Puts the element in a window of its own: only the window's identity matters to these tests.</summary>
	private static XamlRoot PutInWindow(UIElement element)
	{
		var visualTree = (VisualTree)RuntimeHelpers.GetUninitializedObject(typeof(VisualTree));
		element.SetVisualTree(visualTree);
		return visualTree.GetOrCreateXamlRoot();
	}

	/// <summary>Paints the view the way its canvas visual does, 8 x 8, and returns the pixels at (1, 1), under the test's
	/// overlay, and at (6, 6).</summary>
	private static (GfxColor UnderOverlay, GfxColor Beside) Paint(WebGpuRenderView view)
	{
		using var bitmap = new GfxBitmap(8, 8);
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(GfxColors.Transparent);
		((Action<object, Size>)_renderCallback.GetValue((GfxCanvasVisualBase)view.Visual)!)(canvas, new Size(8, 8));
		return (Pixel(1), Pixel(6));

		GfxColor Pixel(int at) => bitmap.GetPixel(at, at).Alpha == 0 ? GfxColors.Transparent : bitmap.GetPixel(at, at);
	}

	private static GfxImage Picture(GfxColor color)
	{
		var bitmap = new GfxBitmap(8, 8);
		bitmap.Erase(color);
		bitmap.SetImmutable();
		return GfxImage.FromBitmap(bitmap);
	}

	/// <summary>Device information that was never read from a device: the tests compare the reference only.</summary>
	private static WebGpuDeviceInfo NewDeviceInfo() => (WebGpuDeviceInfo)RuntimeHelpers.GetUninitializedObject(typeof(WebGpuDeviceInfo));

	private sealed class RecordingRenderer(List<string> calls) : IWebGpuRenderer
	{
		internal WebGpuFrame? Frame { get; private set; }

		public void OnDeviceReady(IWebGpuDeviceSource device) => calls.Add("renderer.OnDeviceReady");

		public void OnRender(WebGpuFrame frame)
		{
			Frame = frame;
			calls.Add("renderer.OnRender");
		}

		public void OnOverlay(GfxCanvas canvas, GfxSize size) => calls.Add("renderer.OnOverlay");

		public void OnDeviceLost(string reason) => calls.Add("renderer.OnDeviceLost:" + reason);
	}

	private sealed class DirectSource(GfxImage image) : IWebGpuDirectFrameSource
	{
		public GfxImage? AcquirePaintImage() => image;

		public GfxImage? CaptureFrame() => null;
	}

	/// <summary>A window's device, asked for by reference only.</summary>
	private sealed class HeadDevice : IHeadGraphiteDevice
	{
		public bool IsAvailable => false;

		public string? UnavailableReason => "A test has no device.";

		public GfxGpuContext? GraphiteContext => null;

		public GfxGpuRecorder? Recorder => null;

		public Instance Instance => default;

		public Adapter Adapter => default;

		public Device Device => default;

		public Queue Queue => default;

		public BackendType Backend => BackendType.Undefined;

		public bool HasUncapturedErrorHandler => false;

		public event Action<GfxGpuContext>? DeviceGoingAway
		{
			add { }
			remove { }
		}
	}

	/// <summary>The view's timer: a tick runs when the test says so.</summary>
	private sealed class StandInTimer : IWebGpuFrameTimer
	{
		private Action? _posted;

		internal StandInTimer() => Last = this;

		internal static StandInTimer? Last { get; private set; }

		public void Schedule(TimeSpan delay, Action callback)
		{
		}

		public void Cancel()
		{
		}

		public bool Post(Action callback)
		{
			_posted = callback;
			return true;
		}

		internal void RunPosted()
		{
			var posted = _posted;
			_posted = null;
			posted?.Invoke();
		}
	}

	/// <summary>A platform's code behind the view that has no GPU: it records what it is asked, and every handle it hands out
	/// is a number of its own that nothing follows.</summary>
	private sealed class StandInProvider : WebGpuRenderViewProvider
	{
		internal const TextureFormat TheFormat = TextureFormat.RGBA16Float;

		//Never read through: the tests compare the addresses.
		private readonly byte[] _handoffs = GC.AllocateArray<byte>(48, pinned: true);
		private (int, int) _size;

		internal StandInProvider(IWebGpuRenderEngineHost host)
		{
			Host = host;
			Frame = new WebGpuFrame(this);
		}

		internal IWebGpuRenderEngineHost Host { get; }

		internal List<string> Calls { get; } = new();

		internal WebGpuRenderPath Path { get; set; }

		internal bool Ready { get; set; }

		internal WebGpuDeviceInfo? Info { get; set; }

		internal bool InTheOpen { get; set; }

		internal bool FrameOwed { get; set; }

		internal WebGpuFrameOutcome Outcome { get; set; } = WebGpuFrameOutcome.Rendered;

		internal WebGpuDeviceGateDecision Gate { get; private set; }

		internal Func<IHeadGraphiteDevice?>? HeadProbe { get; private set; }

		internal CommandEncoder TheEncoder => new(8);

		internal override WebGpuFrame Frame { get; }

		internal override WebGpuRenderPath RenderPath => Path;

		internal override bool IsDeviceReady => Ready;

		internal override WebGpuDeviceInfo? DeviceInfo => Info;

		internal override (int Width, int Height) PixelSize => _size;

		internal override WebGpuDeviceOptions? DeviceOptions { get; set; }

		internal override bool RequireOwnedDevice { get; set; }

		internal override GfxColor ClearColor { get; set; }

		internal override void SetPixelSize(int width, int height) => _size = (width, height);

		internal override void Attach(WebGpuDeviceGateDecision gate, Func<IHeadGraphiteDevice?>? headProbe)
		{
			Gate = gate;
			HeadProbe = headProbe;
			Calls.Add("Attach");
		}

		internal override void Detach() => Calls.Add("Detach");

		internal override WebGpuFrameOutcome OpenFrame(bool wait)
		{
			Calls.Add($"OpenFrame({wait})");
			FrameOwed = false;
			Frame.IsOpen = Outcome == WebGpuFrameOutcome.Rendered;
			return Outcome;
		}

		internal override void EndFrame(bool allowDeferredPresent)
		{
			Calls.Add($"EndFrame({allowDeferredPresent})");
			Frame.IsOpen = false;
		}

		internal override bool FlushPendingFrame()
		{
			Calls.Add("FlushPendingFrame");
			return true;
		}

		internal override bool TryRequestFrameAfterLoss()
		{
			Calls.Add("TryRequestFrameAfterLoss");
			return FrameOwed;
		}

		internal override WebGpuRenderViewHandoff* ViewHandoff => (WebGpuRenderViewHandoff*)At(0);

		internal override CodebrixDeviceHandoff* DeviceHandoff => (CodebrixDeviceHandoff*)At(16);

		internal override CodebrixFrameHandoff* FrameHandoff => (CodebrixFrameHandoff*)At(32);

		public override Instance Instance => new(1);

		public override Adapter Adapter => new(2);

		public override Device Device => new(3);

		public override Queue Queue => new(4);

		public override BackendType Backend => BackendType.Metal;

		public override bool HasUncapturedErrorHandler => true;

		public override Texture Texture => InTheOpen ? new(5) : default;

		public override TextureView TextureView => InTheOpen ? new(6) : default;

		public override TextureFormat Format => TheFormat;

		public override int Width => 11;

		public override int Height => 12;

		public override int SampleCount => 13;

		public override TextureUsage Usage => TextureUsage.StorageBinding;

		public override bool IsInWebGpuPass => true;

		public override CommandEncoder BeginWebGpuPass()
		{
			Calls.Add("BeginWebGpuPass");
			return TheEncoder;
		}

		public override void EndWebGpuPass() => Calls.Add("EndWebGpuPass");

		private void* At(int offset) => (void*)System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(_handoffs, offset);
	}
}
