using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Extensions;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Platform.UI.Xaml.Core;
using Microsoft.UI.Xaml;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the way from the head's own GPU device to an application's <see cref="SKCanvasElement"/>: the device announces
/// that it goes, <see cref="SdlRendering"/> passes it on, and each loaded element is told while the context still works.
/// There is no window; the device runs on WebGPU's software adapter. The element's side alone is fenced by
/// SKCanvasElementTests in Platform.UI.Headless.Tests.
/// </summary>
public sealed class SKCanvasElementDeviceNoticeTests : IDisposable
{
	private static readonly Dictionary<object, IHeadGraphiteDevice> _heads = [];

	private readonly SdlRendering _rendering = new(null!);
	private readonly SdlGpuDevice _gpu;

	static SKCanvasElementDeviceNoticeTests()
	{
		// The Application type registers the canvas visual when it is first used; no application starts here.
		RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);

		// What the host registers when it runs. No host runs in this suite, and a type can be registered once.
		ApiExtensibility.Register(typeof(IHeadGraphiteDevice), owner => _heads.GetValueOrDefault(owner)!);
	}

	public SKCanvasElementDeviceNoticeTests()
	{
		_heads.Clear();
		_gpu = SdlGpuDevice.TryCreateWithoutWindow(static () => { }, out var reason, _rendering.AnnounceDeviceGoingAway)
			?? throw new InvalidOperationException(reason);
	}

	public void Dispose() => _gpu.Dispose();

	[Fact]
	public void an_element_is_told_before_the_device_goes_and_can_still_use_the_context()
	{
		//Arrange
		var expected = _gpu.Graphite;
		var couldBeUsed = false;
		var element = Load(new ListeningElement(context =>
		{
			using var recorder = context.CreateRecorder();
			couldBeUsed = _gpu.IsUsable && recorder is not null;
		}));

		//Act
		_gpu.Dispose();

		//Assert
		element.Told.Should().Be(1);
		ReferenceEquals(element.Named, expected).Should().BeTrue();
		couldBeUsed.Should().BeTrue();
	}

	[Fact]
	public void an_override_that_fails_keeps_neither_the_other_elements_nor_the_head_from_doing_their_part()
	{
		//Arrange
		var before = Load(new ListeningElement(static _ => { }));
		var failing = Load(new ListeningElement(static _ => throw new InvalidOperationException("on purpose")));
		var after = Load(new ListeningElement(static _ => { }));

		//Act
		_gpu.Dispose();

		//Assert
		before.Told.Should().Be(1);
		failing.Told.Should().Be(1);
		after.Told.Should().Be(1);
		_gpu.IsUsable.Should().BeFalse();
		_gpu.Device.IsNull.Should().BeTrue();
	}

	[Fact]
	public void an_element_that_was_unloaded_is_not_told()
	{
		//Arrange
		var element = Load(new ListeningElement(static _ => { }));
		element.OnElementUnloaded();

		//Act
		_gpu.Dispose();

		//Assert
		element.Told.Should().Be(0);
	}

#if DEBUG
	[Fact]
	public void a_device_that_was_destroyed_on_purpose_is_not_handed_out_any_more()
	{
		//Act
		_gpu.Break(asLoss: false);

		//Assert
		_gpu.IsUsable.Should().BeFalse();
		_gpu.WasDestroyed.Should().BeTrue();
	}
#endif

	/// <summary>Puts an element in a window of its own that the device draws.</summary>
	private ListeningElement Load(ListeningElement element)
	{
		var visualTree = (VisualTree)RuntimeHelpers.GetUninitializedObject(typeof(VisualTree));
		element.SetVisualTree(visualTree);
		_heads[visualTree.GetOrCreateXamlRoot()] = new WindowlessHead(_rendering, _gpu);
		element.RaiseLoaded();
		return element;
	}

	private sealed partial class ListeningElement(Action<SKGraphiteContext> onGoingAway) : SKCanvasElement
	{
		internal int Told { get; private set; }

		internal SKGraphiteContext? Named { get; private set; }

		protected override void RenderOverride(SKCanvas canvas, Size area)
		{
		}

		protected override void OnGraphiteContextGoingAway(SKGraphiteContext context)
		{
			Told++;
			Named = context;
			onGoingAway(context);
		}
	}

	/// <summary><see cref="HeadGraphiteDevice"/> without its window.</summary>
	private sealed class WindowlessHead(SdlRendering rendering, SdlGpuDevice gpu) : IHeadGraphiteDevice
	{
		public bool IsAvailable => gpu.IsUsable;

		public string? UnavailableReason => IsAvailable ? null : "the device went";

		public SKGraphiteContext? GraphiteContext => IsAvailable ? gpu.Graphite : null;

		public SKGraphiteRecorder? Recorder => IsAvailable ? gpu.Recorder : null;

		public Instance Instance => gpu.Instance;

		public Adapter Adapter => gpu.Adapter;

		public Device Device => gpu.Device;

		public Queue Queue => gpu.Queue;

		public BackendType Backend => gpu.Backend;

		public bool HasUncapturedErrorHandler => true;

		public event Action<SKGraphiteContext>? DeviceGoingAway
		{
			add => rendering.DeviceGoingAway += value;
			remove => rendering.DeviceGoingAway -= value;
		}
	}
}
