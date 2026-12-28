#if DEBUG
using System.Globalization;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>The script commands of <see cref="SdlDebugHooks"/> for the GPU renderer. In Debug builds only.</summary>
internal static unsafe class SdlDebugGpu
{
	/// <summary>Runs a command.</summary>
	/// <param name="command">Its name.</param>
	/// <param name="arguments">What follows the name.</param>
	/// <param name="window">The newest window.</param>
	/// <param name="log">Writes a line.</param>
	/// <returns>False for a name that is not one of these.</returns>
	internal static bool TryExecute(string command, string arguments, SdlWindow window, Action<string> log)
	{
		switch (command)
		{
			case "gpu": // the device in use, and what every adapter says about the window
				DescribeGpu(window, log);
				break;
			case "seam": // what an add-in gets for the window
				log($"seam: {(ApiExtensibility.CreateInstance<IHeadGraphiteDevice>(window.XamlRoot!, out var head) ? $"available {head.IsAvailable}, {head.Backend}, recorder {head.Recorder is not null}, reason '{head.UnavailableReason}'" : "none")}");
				break;
			case "losegpu": // the device breaks; with "destroyed" as if the application had destroyed it
				if (window.Host.Rendering.Gpu is { } gpu)
				{
					gpu.Break(asLoss: arguments != "destroyed");
				}
				else
				{
					log("losegpu: there is no device");
				}

				break;
			case "probe": // opens a window with a GfxCanvasElement that reports the recorder it gets
				ShowContent("probe", new RecorderProbe(log));
				break;
			case "failframes": // every GPU frame fails from now on
				GraphiteWindowRenderer.FailsForDebug = true;
				break;
			case "closeinframe": // the newest window closes itself while it is drawn
				void OnRendering(object? sender, object e)
				{
					Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
					window.Window!.Close();
				}

				Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
				break;
			case "acrylic": // opens a window with stripes behind an AcrylicBrush, which reads what is drawn already
				ShowContent("acrylic", CreateAcrylicPage());
				break;
			case "images": // count size: opens a window that draws so many square raster images, one after the other
				var words = arguments.Split(' ');
				ShowContent("images", new ImagesProbe(int.Parse(words[0], CultureInfo.InvariantCulture), int.Parse(words[1], CultureInfo.InvariantCulture)));
				break;
			case "frames": // starts counting the time spent drawing, or reports it
				log($"frames: {window.TakeDrawTimes()}");
				break;
			default:
				return false;
		}

		return true;
	}

	private static void ShowContent(string title, UIElement content)
		=> new Window { Title = title, Content = new Grid { Children = { content } } }.Activate();

	private static StackPanel CreateAcrylicPage()
	{
		// A panel that lies over the stripes: the negative margin moves it up.
		var page = new StackPanel();
		for (var i = 0; i < 10; i++)
		{
			page.Children.Add(new Border { Height = 40, Background = new SolidColorBrush(i % 2 == 0 ? Microsoft.UI.Colors.Red : Microsoft.UI.Colors.Blue) });
		}

		page.Children.Add(new Border
		{
			Width = 400,
			Height = 300,
			Margin = new Thickness(0, -350, 0, 0),
			Background = new AcrylicBrush { TintColor = Microsoft.UI.Colors.White, TintOpacity = 0.2, FallbackColor = Microsoft.UI.Colors.Lime, AlwaysUseFallback = false },
		});
		return page;
	}

	private static void DescribeGpu(SdlWindow window, Action<string> log)
	{
		if (window.Host.Rendering.Gpu is not { IsUsable: true } gpu)
		{
			log("gpu: none in use");
			return;
		}

		log($"gpu: in use: {gpu.AdapterName} at {PciAddress(gpu.Device)}; 16-bit textures {WebGpu.DeviceHasFeature(gpu.Device, (FeatureName)NativeFeature.TextureFormat16bitNorm) != 0}, largest texture {gpu.Graphite.MaxTextureSize}, images {gpu.Images.Bytes / 1024} KB, flushed {gpu.Images.FlushCount} times, Graphite {gpu.Graphite.CurrentBudgetedBytes / 1024} KB of {gpu.Graphite.MaxBudgetedBytes / 1024} KB");

		// A second surface on the window, only to ask: it is never configured.
		using var surface = SdlGpuSurface.Create(gpu.Instance, window, out var reason);
		if (surface is null)
		{
			log($"gpu: {reason}");
			return;
		}

		var adapters = new Adapter[(int)WebGpu.InstanceEnumerateAdapters(gpu.Instance, null, null)];
		fixed (Adapter* list = adapters)
		{
			_ = WebGpu.InstanceEnumerateAdapters(gpu.Instance, null, list);
		}

		foreach (var adapter in adapters)
		{
			var choice = surface.Ask(adapter, out reason);
			log($"gpu: adapter {WebGpuAdapterDescription.FromAdapter(adapter)}: {(choice is { } offered ? $"can show the window: {offered}" : $"cannot show the window: {reason}")}");
			WebGpu.AdapterRelease(adapter);
		}
	}

	// Two identical GPUs have the same name; their place on the bus tells them apart.
	private static string PciAddress(Device device)
	{
		CodebrixVulkanDeviceInfo info = default;
		if (WebGpu.CodebrixDeviceGetVulkanInfo(device, &info) != Status.Success || info.GetInstanceProcAddr is null)
		{
			return "an unknown place";
		}

		var getProcAddress = (delegate* unmanaged<void*, byte*, void*>)info.GetInstanceProcAddr;
		delegate* unmanaged<void*, void*, void> getProperties;
		fixed (byte* name = "vkGetPhysicalDeviceProperties2\0"u8)
		{
			getProperties = (delegate* unmanaged<void*, void*, void>)getProcAddress(info.Instance, name);
		}

		if (getProperties is null)
		{
			return "an unknown place";
		}

		// VkPhysicalDevicePCIBusInfoPropertiesEXT, chained to a VkPhysicalDeviceProperties2 (840 bytes; more is reserved).
		var pci = stackalloc uint[8];
		new Span<uint>(pci, 8).Clear();
		pci[0] = 1000212000;
		var properties = stackalloc ulong[256];
		new Span<ulong>(properties, 256).Clear();
		*(uint*)properties = 1000059001;
		properties[1] = (ulong)pci;
		getProperties(info.PhysicalDevice, properties);
		return $"PCI {pci[4]:x4}:{pci[5]:x2}:{pci[6]:x2}.{pci[7]}";
	}

	/// <summary>Draws raster images Skia has not seen before, one per frame.</summary>
	private sealed partial class ImagesProbe(int count, int size) : GfxCanvasElement
	{
		private int _drawn;

		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			using var bitmap = new GfxBitmap(size, size, GfxColorType.Bgra8888, GfxAlphaType.Premul);
			bitmap.Erase(new GfxColor((byte)(_drawn * 5), 128, 0));
			using var image = GfxImage.FromBitmap(bitmap);
			canvas.DrawImage(image, new GfxRect(0, 0, 200, 200), GfxSamplingOptions.Default);
			if (++_drawn < count)
			{
				DispatcherQueue.TryEnqueue(Invalidate);
			}
		}
	}

	/// <summary>
	/// Draws a raster image and one it put on the GPU itself, and reports whether the recorder it is given is the head's.
	/// </summary>
	private sealed partial class RecorderProbe(Action<string> log) : GfxCanvasElement
	{
		private static readonly GfxImageInfo _info = new(64, 64, GfxColorType.Bgra8888, GfxAlphaType.Premul);

		private readonly GfxImage _raster = Plain(GfxColors.Red);
		private GfxGpuRecorder? _recorder;
		private GfxImage? _texture;

		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			var recorder = GraphiteRecorder;
			var heads = SdlDebugHooks.Host.Rendering.Gpu?.Recorder;
			var context = GraphiteContext;
			var headsContext = SdlDebugHooks.Host.Rendering.Gpu?.Graphite;
			log($"probe: recorder {(recorder is null ? "null" : "given")}, the head's {ReferenceEquals(recorder, heads)}, changed {!ReferenceEquals(recorder, _recorder)}, context {(context is null ? "null" : "given")}, the head's {ReferenceEquals(context, headsContext)}");
			if (!ReferenceEquals(recorder, _recorder))
			{
				_texture?.Dispose();
				_texture = null;
				_recorder = recorder;
			}

			if (recorder is not null && _texture is null)
			{
				using var blue = Plain(GfxColors.Blue);
				_texture = blue.ToTextureImage(recorder);
			}

			canvas.DrawImage(_raster, 0, 0, GfxSamplingOptions.Default);
			if (_texture is not null)
			{
				canvas.DrawImage(_texture, 100, 0, GfxSamplingOptions.Default);
			}
		}

		private static GfxImage Plain(GfxColor color)
		{
			using var bitmap = new GfxBitmap(_info);
			bitmap.Erase(color);
			return GfxImage.FromBitmap(bitmap);
		}
	}
}
#endif
